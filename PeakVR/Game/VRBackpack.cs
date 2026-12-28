using System.Collections.Generic;
using PeakVR.XR;
using Photon.Pun;
using UnityEngine;

namespace PeakVR.Game;

/// <summary>
/// The backpack as a real object. Reach behind you and grip to take it off, hold it by its handle, take things out with
/// the other hand or let go of them in one of the boxes to put them in, then let go behind your back to wear it or
/// anywhere else to drop it.
/// Everything that changes the game goes through PEAK's own messages, so nobody else needs the mod.
/// </summary>
public static class VRBackpack
{
    private const float ItemReach = 0.13f;
    /// <summary>From the middle of a slot to the item or the hand with it, whichever is nearer.</summary>
    private const float StashReach = 0.2f;
    /// <summary>How near a hand has to be to a backpack for its slots to show.</summary>
    private const float SlotSight = 0.75f;
    private const float HandleReach = 0.18f;
    /// <summary>Slots can stick out of the part of a backpack that can be felt.</summary>
    private const float SearchReach = 0.4f;
    private const float PickupTimeout = 2f;
    /// <summary>Full of gear, so nobody is throwing one of these very hard.</summary>
    private const float MaxThrowSpeed = 9f;

    /// <summary>A backpack within reach, whoever it belongs to.</summary>
    private struct Pack
    {
        public BackpackVisuals Visuals;
        public Backpack OnGround;
        public Character Wearer;
        public int Slots;
    }

    private static readonly List<Pack> Near = new();
    private static readonly Collider[] Overlaps = new Collider[96];
    private static readonly HashSet<Item> Shown = new();
    private static readonly bool[] WasReady = new bool[2];

    private static int hand = -1;
    private static HeldPack held;
    private static bool gripLetGo;

    // Picking one up off the ground has to go through the host first.
    private static Backpack wanted;
    private static Vector3 wantedFrom;
    private static float wantedSince;
    private static bool asked;

    private static float stashedAt = -10f;
    /// <summary>The slot that the item in the hand is inside of. Null when it isn't in any.</summary>
    private static Transform aimedSlot;

    /// <summary>The hand carrying the backpack, or -1.</summary>
    public static int Hand => held != null ? hand : -1;

    public static bool IsUsing(int index) => hand == index;

    private static bool JustStashed => Time.time - stashedAt < 0.4f;

    /// <summary>PEAK never draws your own backpack, because on a monitor you can't see your back.</summary>
    public static bool IsShowing(BackpackOnBackVisuals visuals) =>
        held != null && Character.localCharacter && held.Fits(Character.localCharacter) && visuals.character == Character.localCharacter
        && visuals == Character.localCharacter.refs.backpackHandler.activeBackpackVisuals;

    private static bool CanUse(Character character)
    {
        CharacterData data = character.data;
        CharacterMovement movement = character.refs.movement;
        return VRRig.InBody && !data.dead && !data.passedOut && !data.fullyPassedOut && !data.carrier && !character.warping
               && !movement.rocketActive && !movement.rocketLit;
    }

    private static bool IsOnBack(Character character) => held == null && wanted == null && HeldPack.IsWorn(character);

    private static bool HoldingItem(Character character) => character.data.currentItem && character.data.currentItem is not Backpack;

    /// <summary>Follows the grip that's already on the backpack.</summary>
    public static void Tick(Character character)
    {
        Hint(character);
        if (hand < 0)
            return;

        ButtonState grip = VRInput.Get(hand).Grip;
        bool toggle = VRSettings.Grip.Value == GripStyle.Toggle;
        gripLetGo |= !grip.Held;
        bool release = toggle ? gripLetGo && grip.Pressed : !grip.Held;

        if (!CanUse(character))
        {
            End();
            return;
        }

        if (held == null)
        {
            WaitForPickup(character, release);
            return;
        }

        if (!HeldPack.IsWorn(character) || !held.Fits(character))
        {
            End();
            return;
        }

        if (!release)
            return;
        if (VRBody.IsBehindBack(hand, lenient: true))
            PutOn(character);
        else
            Drop(character);
    }

    /// <summary>A light tick in the hand means "gripping here does something with a backpack".</summary>
    private static void Hint(Character character)
    {
        for (int i = 0; i < 2; i++)
        {
            bool ready = CanUse(character) && !IsUsing(i) && !VRClimber.IsHolding(i)
                         && ((IsOnBack(character) && !VRItems.IsIn(i) && VRBody.IsBehindBack(i)) || (VRItems.IsIn(i) && TryFindSpace(character, i, out _, out _)));
            if (ready && !WasReady[i])
                Haptics.Pulse(VRInput.Get(i), 0.25f, 0.03f);
            WasReady[i] = ready;
        }
    }

    /// <summary>Letting go of an item inside a backpack's slot, or behind your back while wearing one, puts it in.</summary>
    public static bool TryStashOnRelease(Character character, int index)
    {
        if (!CanUse(character) || !HoldingItem(character))
            return false;
        if (TryStash(character, index))
            return true;
        // Full, or this item is too big for it.
        if (IsOnBack(character) && VRBody.IsBehindBack(index))
            Haptics.Pulse(VRInput.Get(index), 0.8f, 0.15f);
        return false;
    }

    /// <summary>Shows the free slots of any backpack nearby. Runs once everything is where it's going to be this frame.</summary>
    public static void ShowSlots(Character character)
    {
        aimedSlot = null;
        bool holding = false;
        if (character && character._refsInitialized && CanUse(character))
        {
            holding = HoldingItem(character) && character.data.currentItem.UIData.canBackpack;
            if (holding && TryFindSpace(character, VRItems.Hand, out Pack pack, out byte slot))
                aimedSlot = pack.Visuals.backpackSlots[slot];
            // Empty hands only need to know about the pack that's open in front of them.
            for (int i = 0; i < 2; i++)
            {
                if (holding ? i == VRItems.Hand : held != null && i != hand)
                    ShowSlotsNear(character, i);
            }
        }
        UI.VRPackSlots.Tick(holding);
    }

    private static void ShowSlotsNear(Character character, int index)
    {
        FindNear(character, index, SlotSight);
        foreach (Pack pack in Near)
        {
            // The one on your own back is behind you, and it isn't drawn anyway.
            if (pack.Wearer == character && held == null)
                continue;
            BackpackData data = pack.Visuals.GetBackpackData();
            for (int i = 0; i < Mathf.Min(pack.Slots, pack.Visuals.backpackSlots.Length); i++)
            {
                if (data == null || data.itemSlots[i].IsEmpty())
                    UI.VRPackSlots.Show(pack.Visuals.backpackSlots[i], pack.Visuals.backpackSlots[i] == aimedSlot);
            }
        }
    }

    /// <summary>The backpack to light up, because this hand could take it from the other one.</summary>
    public static IInteractible FindGlow(Character character, int index)
    {
        if (!CanUse(character) || IsUsing(index) || VRClimber.IsHolding(index) || VRItems.IsIn(index))
            return null;
        return CanTakeOver(index) ? character.refs.backpackHandler.activeBackpackVisuals : null;
    }

    /// <summary>True when this hand could take the backpack from the other one.</summary>
    private static bool CanTakeOver(int index) =>
        held != null && hand != index && (held.Handle - VRRig.HandPosition(index)).magnitude <= HandleReach * VRRig.Scale;

    /// <summary>Gives the backpack first refusal of a grip. Returns true if it took it.</summary>
    public static bool TryGrip(Character character, int index, IInteractible touched)
    {
        if (hand == index || !CanUse(character))
            return hand == index;

        if (touched is Item { itemState: ItemState.InBackpack })
            return false;

        if (hand >= 0)
        {
            // Pass it from one hand to the other.
            if (!CanTakeOver(index))
                return false;
            hand = index;
            gripLetGo = false;
            Haptics.Pulse(VRInput.Get(index), 0.5f, 0.05f);
            return true;
        }

        // While climbing, a hold within reach matters more than the backpack.
        bool wantsHold = character.data.isClimbingAnything && VRClimber.CanGrabWith(index);
        if (IsOnBack(character) && VRBody.IsBehindBack(index) && !wantsHold)
        {
            hand = index;
            gripLetGo = false;
            Begin(character);
            PlaySound(character);
            return true;
        }

        if (touched is not Backpack backpack || backpack.itemState != ItemState.Ground || backpack.blockInteraction
            || character.data.isClimbingAnything || !character.player.HasEmptySlot(backpack.itemID))
            return false;

        hand = index;
        gripLetGo = false;
        wanted = backpack;
        wantedFrom = backpack.Center();
        wantedSince = Time.time;
        asked = false;
        Haptics.Pulse(VRInput.Get(index), 0.4f, 0.04f);
        return true;
    }

    private static void WaitForPickup(Character character, bool release)
    {
        if (!character.player.backpackSlot.IsEmpty())
        {
            wanted = null;
            Begin(character, wantedFrom);
            // Let go before the host answered, so it should end up wherever the hand is now.
            if (release && !VRBody.IsBehindBack(hand, lenient: true))
                Drop(character);
            else if (release)
                End();
            return;
        }

        if ((!wanted && !asked) || (release && !asked) || Time.time - wantedSince > PickupTimeout)
        {
            End();
            return;
        }

        if (asked || character.refs.items.lastEquippedSlotTime + 0.25f > Time.time)
            return;
        asked = true;
        wantedSince = Time.time;
        wanted.Wear(character);
    }

    private static void Begin(Character character, Vector3? from = null)
    {
        held = new HeldPack(character, from);
        Haptics.Pulse(VRInput.Get(hand), 0.6f, 0.06f);
    }

    private static void End()
    {
        held?.PutBack();
        held = null;
        wanted = null;
        hand = -1;
        foreach (Item item in Shown)
        {
            if (item && item.itemState == ItemState.InBackpack)
                SetVisible(item, false);
        }
        Shown.Clear();
    }

    private static void PutOn(Character character)
    {
        Haptics.Pulse(VRInput.Get(hand), 0.5f, 0.08f);
        End();
        PlaySound(character);
    }

    private static void PlaySound(Character character)
    {
        foreach (SFX_Instance sound in character.refs.backpackHandler.wearSFX)
        {
            if (sound)
                sound.Play(character.Center);
        }
    }

    private static void Drop(Character character)
    {
        Vector3 position = VRBody.OutOfRock(character, held.Center, 0.15f);
        VRController controller = VRInput.Get(hand);
        controller.GetThrow(out Vector3 velocity, out _);
        Haptics.Pulse(controller, 0.3f, 0.04f);
        End();
        List<PhotonView> dropped = character.refs.items.droppedItems;
        int before = dropped.Count;
        character.refs.items.photonView.RPC("DropItemFromSlotRPC", RpcTarget.All, (byte)Player.BACKPACKSLOTINDEX, position);
        // The host makes the dropped backpack, and nothing in PEAK's message says how fast it should be going.
        if (dropped.Count > before && dropped[^1] && dropped[^1].TryGetComponent(out Rigidbody body))
            body.linearVelocity = Vector3.ClampMagnitude(VRRig.DirectionToWorld(velocity) * VRRig.Scale, MaxThrowSpeed) + VRRig.Velocity;
    }

    /// <summary>Moves the carried pack to the hand, after everything else has moved.</summary>
    public static void Place(float dt)
    {
        Character character = Character.localCharacter;
        if (held == null || !character || !held.Fits(character))
            return;
        VRHands.GetAxes(hand, out Vector3 fingers, out Vector3 palm);
        held.Place(VRHands.Palm(hand), Quaternion.LookRotation(fingers, palm), dt);
        if (dt <= 0f)
            return;
        foreach (Item item in character.refs.backpackHandler.activeBackpackVisuals.spawnedVisualItems.Values)
        {
            if (item && Shown.Add(item))
                SetVisible(item, true);
        }
    }

    /// <summary>What's in your own backpack is hidden while it's on your back.</summary>
    public static void SetVisible(Item item, bool visible)
    {
        foreach (Renderer renderer in item.GetComponentsInChildren<Renderer>(true))
            renderer.forceRenderingOff = !visible;
    }

    private static void FindNear(Character character, int index, float reach)
    {
        Near.Clear();
        if (held != null && hand != index)
        {
            BackpackOnBackVisuals mine = character.refs.backpackHandler.activeBackpackVisuals;
            Near.Add(new Pack { Visuals = mine, Wearer = character, Slots = mine.slotCount });
        }

        int count = Physics.OverlapSphereNonAlloc(VRRig.HandPosition(index), reach * VRRig.Scale, Overlaps, HelperFunctions.AllPhysical, QueryTriggerInteraction.Collide);
        for (int i = 0; i < count; i++)
        {
            var ground = Overlaps[i].GetComponentInParent<Backpack>();
            var worn = ground ? null : Overlaps[i].GetComponentInParent<BackpackOnBackVisuals>();
            Pack pack = default;
            if (ground && ground.itemState == ItemState.Ground && ground.TryGetComponent(out ItemBackpackVisuals visuals))
                pack = new Pack { Visuals = visuals, OnGround = ground, Slots = ground.slotCount };
            else if (worn && worn.character && worn.character != character)
                pack = new Pack { Visuals = worn, Wearer = worn.character, Slots = worn.slotCount };
            if (pack.Visuals && !Near.Exists(p => p.Visuals == pack.Visuals))
                Near.Add(pack);
        }
    }

    /// <summary>Something inside an open backpack that the hand is touching.</summary>
    public static Item FindPackedItem(Character character, int index)
    {
        if (!VRItems.CanTakeAnother(character, index))
            return null;
        FindNear(character, index, SearchReach);
        Vector3 position = VRRig.HandPosition(index);
        Item best = null;
        float bestDistance = ItemReach * VRRig.Scale;
        foreach (Pack pack in Near)
        {
            foreach (Item item in pack.Visuals.spawnedVisualItems.Values)
            {
                if (!item || !item.gameObject.activeInHierarchy || item.itemState != ItemState.InBackpack || !character.player.HasEmptySlot(item.itemID))
                    continue;
                float distance = Mathf.Min((item.Center() - position).magnitude, (item.transform.position - position).magnitude);
                if (distance >= bestDistance)
                    continue;
                bestDistance = distance;
                best = item;
            }
        }
        return best;
    }

    /// <summary>Finds the free slot nearest the hand, in any backpack it's touching or in the one on your back.</summary>
    private static bool TryFindSpace(Character character, int index, out Pack found, out byte slot)
    {
        found = default;
        slot = 0;
        Item item = character.data.currentItem;
        if (!item || !item.UIData.canBackpack || character.refs.items.currentSelectedSlot.IsNone || JustStashed)
            return false;

        FindNear(character, index, SearchReach);
        bool behind = Near.Count == 0 && IsOnBack(character) && VRBody.IsBehindBack(index);
        if (behind)
        {
            BackpackOnBackVisuals mine = character.refs.backpackHandler.activeBackpackVisuals;
            Near.Add(new Pack { Visuals = mine, Wearer = character, Slots = mine.slotCount });
        }

        Vector3 position = VRRig.HandPosition(index);
        Vector3 center = item.Center();
        float best = behind ? float.MaxValue : StashReach * VRRig.Scale;
        bool any = false;
        foreach (Pack pack in Near)
        {
            BackpackData data = pack.Visuals.GetBackpackData();
            for (byte i = 0; i < Mathf.Min(pack.Slots, pack.Visuals.backpackSlots.Length); i++)
            {
                if (data != null && !data.itemSlots[i].IsEmpty())
                    continue;
                // Long things go in by whichever part of them gets there.
                Vector3 place = pack.Visuals.backpackSlots[i].position;
                float distance = Mathf.Min((place - position).magnitude, (place - center).magnitude);
                if (distance >= best)
                    continue;
                best = distance;
                found = pack;
                slot = i;
                any = true;
            }
        }
        return any;
    }

    private static bool TryStash(Character character, int index)
    {
        if (!TryFindSpace(character, index, out Pack pack, out byte slot))
            return false;
        stashedAt = Time.time;
        if (pack.OnGround)
            pack.OnGround.Stash(character, slot);
        else
            pack.Wearer.refs.backpackHandler.StashInBackpack(character, slot);
        Haptics.Pulse(VRInput.Get(index), 0.5f, 0.06f);
        return true;
    }
}
