using PeakVR.XR;
using Photon.Pun;
using UnityEngine;
using Zorro.Core;

namespace PeakVR.Game;

/// <summary>
/// The one item a scout can hold, in whichever real hand took it. It stays for as long as the grip is squeezed, and
/// leaves with the hand's own speed when it lets go: into a backpack, onto the tool belt, or through the air.
/// </summary>
public static class VRItems
{
    /// <summary>Faster than anyone can throw, so only tracking glitches run into it.</summary>
    private const float MaxThrowSpeed = 25f;
    /// <summary>Some things aren't meant to be thrown far, only put down.</summary>
    private const float MaxPlaceSpeed = 2f;
    private const float StickyThrowSpeed = 3f;
    /// <summary>How long after a grip its item may still arrive, since the host has to agree first.</summary>
    private const float PickupPatience = 2f;
    private const float MouthDistance = 0.17f;
    private const float MouthDelay = 0.15f;
    private const float DefaultCurl = 0.65f;
    /// <summary>How close the empty hand has to get to an item to take it out of the other one, in metres.</summary>
    private const float PassReach = 0.09f;
    /// <summary>An item that turns into another one, like a peeled fruit, shouldn't jump to the other hand.</summary>
    private const float SameItemGap = 1f;
    // Seconds. Things from further away take a little longer to arrive.
    private const float ShortestFlight = 0.08f;
    private const float LongestFlight = 0.24f;
    private const float FlightPerMetre = 0.11f;

    /// <summary>The fingers are closed around the item, so opening them lets go of it.</summary>
    private static bool closed;
    /// <summary>With a toggled grip, the button has been let go of since the item arrived.</summary>
    private static bool opened;
    private static float expectedUntil;
    private static int expectedHand;
    /// <summary>The hand asked for it with its grip, so it has to keep squeezing to keep it.</summary>
    private static bool expectedByGrip;
    /// <summary>Where the item was when the hand reached for it, so it can be seen coming.</summary>
    private static Pose? expectedFrom;
    /// <summary>How the hand took hold of the item it's waiting for, and of the one it has. Null means PEAK's own spot.</summary>
    private static Grasp expected;
    private static ushort expectedId;
    private static Grasp grasp;
    private static float atMouthFor;
    private static bool eating;

    private static Item currentItem;
    private static bool edible;
    private static float lastHeldAt = -10f;

    private static Pose flightFrom;
    private static float flightStart = -10f;
    private static float flightTime;

    /// <summary>The hand that has the item, or had the last one.</summary>
    public static int Hand { get; private set; } = 1;

    private static VRController Controller => VRInput.Get(Hand);

    /// <summary>The hand whose trigger uses things: the one with the item in it, or the main one.</summary>
    public static int UseHand
    {
        get
        {
            Character character = Character.localCharacter;
            return character && character.data.currentItem ? Hand : MainHand;
        }
    }

    private static int MainHand => VRInput.Main.IsLeft ? 0 : 1;

    /// <summary>True when this is the hand with something in it.</summary>
    public static bool IsIn(int hand)
    {
        Character character = Character.localCharacter;
        return hand == Hand && character && character.data.currentItem;
    }

    /// <summary>Scouts only hold one thing. Taking another with the free hand puts this one away, if it fits in a pocket.</summary>
    public static bool CanTakeAnother(Character character, int hand)
    {
        Item item = character.data.currentItem;
        return !item || (hand != Hand && item.UIData.canPocket && item is not Backpack && !character.data.currentStickyItem);
    }

    public static bool WantsScroll(Item item)
    {
        if (item.OnScrollForwardHeld != null || item.OnScrollBackwardHeld != null)
        {
            // Binoculars only zoom while they're up; otherwise the stick should still switch items.
            return !item.TryGetComponent(out Action_ShowBinocularOverlay binoculars) || binoculars.binocularsActive;
        }
        return item.OnScrollForwardPressed != null || item.OnScrollBackwardPressed != null;
    }

    public static void ApplyTo(Character character, CharacterInput input)
    {
        Item item = character.data.currentItem;
        Refresh(item);
        if (item == null)
        {
            closed = false;
            StopEating(input);
            return;
        }

        UpdateEating(character, input, item);
        UpdateGrip(character, item);
    }

    private static void Refresh(Item item)
    {
        bool justHadOne = Time.time - lastHeldAt < SameItemGap;
        if (item)
            lastHeldAt = Time.time;
        if (item == currentItem)
            return;

        currentItem = item;
        closed = opened = false;
        // Arrives as a brand new object, but it's the same thing the hand closed around a moment ago.
        if (item)
        {
            bool mine = Time.time < expectedUntil;
            if (mine)
                Hand = expectedHand;
            else if (!justHadOne || !Controller.Grip.Held)
                Hand = MainHand;
            bool same = mine && item.itemID == expectedId;
            grasp = same ? expected : null;
            if (same && expectedFrom is Pose from)
                Fly(from);
            // A grip that was let go of while the item was still on its way shouldn't end up holding it.
            closed = mine && expectedByGrip && VRSettings.Grip.Value == GripStyle.Hold;
            expectedUntil = 0f;
            expected = null;
            expectedFrom = null;
        }
        edible = item != null && item.UIData.hasMainInteract
                 && (item.GetComponent<Action_Consume>() || item.GetComponent<Action_ConsumeAndSpawn>())
                 && item.GetComponent<Action_RestoreHunger>();
    }

    private static void UpdateEating(Character character, CharacterInput input, Item item)
    {
        if (!edible || !VRSettings.EatAtMouth.On || !character.CanDoInput() || !item.CanUsePrimary())
        {
            StopEating(input);
            return;
        }

        Vector3 mouth = VRInput.HeadPosition + VRInput.HeadRotation * new Vector3(0f, -0.09f, 0.07f);
        float reach = MouthDistance * (eating ? 1.4f : 1f);
        // Held by one end, it's the food that has to get there rather than the hand.
        float distance = Mathf.Min((Controller.Position - mouth).magnitude, (item.Center() - VRRig.ToWorld(mouth)).magnitude / VRRig.Scale);
        bool atMouth = Controller.Tracked && distance < reach;
        atMouthFor = atMouth ? atMouthFor + Time.deltaTime : 0f;
        if (atMouthFor < MouthDelay)
        {
            StopEating(input);
            return;
        }

        if (!eating)
            input.usePrimaryWasPressed = true;
        eating = true;
        input.usePrimaryIsPressed = true;
        input.usePrimaryWasReleased = false;
        if (Time.frameCount % 12 == 0)
            Haptics.Pulse(Controller, 0.2f, 0.02f);
    }

    private static void StopEating(CharacterInput input)
    {
        if (!eating)
            return;
        eating = false;
        if (!input.usePrimaryIsPressed)
            input.usePrimaryWasReleased = true;
    }

    /// <summary>How far the fingers close around whatever is in the hand.</summary>
    public static float Curl => grasp?.Curl ?? DefaultCurl;

    /// <summary>Call when this hand is about to bring an item.</summary>
    /// <param name="touched">The item in the world that it's reaching for, if there is one.</param>
    /// <param name="far">It's out of arm's reach, so the hand isn't on any particular part of it.</param>
    /// <param name="byGrip">The hand is squeezing its grip, rather than having pressed a button.</param>
    public static void Expect(int hand, Item touched = null, bool far = false, bool byGrip = true)
    {
        expectedUntil = Time.time + PickupPatience;
        expectedHand = hand;
        expectedByGrip = byGrip;
        expected = touched && !far && touched.itemState == ItemState.Ground ? Grasp.Measure(touched, hand) : null;
        expectedFrom = touched ? new Pose(touched.transform.position, touched.transform.rotation) : null;
        expectedId = touched ? touched.itemID : default;
    }

    /// <summary>PEAK scatters stand-ins around that only turn into real items once somebody takes them.</summary>
    public static void Expect(int hand, FakeItem fake, bool byGrip)
    {
        Expect(hand, (Item)null, byGrip: byGrip);
        expectedFrom = new Pose(fake.transform.position, fake.transform.rotation);
        expectedId = fake.realItemPrefab.itemID;
    }

    /// <summary>Takes the item out of the other hand. Returns true if this hand was close enough to.</summary>
    public static bool TryPass(Character character, int hand)
    {
        Item item = character.data.currentItem;
        if (!CanPass(character, hand))
            return false;

        int before = Hand;
        Fly(new Pose(item.transform.position, item.transform.rotation));
        Hand = hand;
        Physics.SyncTransforms();
        grasp = Grasp.Measure(item, hand);
        closed = VRInput.Get(hand).Grip.Held;
        opened = false;
        // The other fingers are still closed, which mustn't grab the next thing they pass.
        VRInteraction.Spend(before);
        Haptics.Pulse(VRInput.Get(hand), 0.4f, 0.04f);
        return true;
    }

    /// <summary>True when this hand is touching what the other one holds.</summary>
    public static bool CanPass(Character character, int hand)
    {
        Item item = character.data.currentItem;
        if (!item || item is Backpack || hand == Hand || !VRInput.Get(hand).Tracked || character.data.currentStickyItem)
            return false;
        Vector3 position = VRRig.HandPosition(hand);
        float reach = PassReach * VRRig.Scale;
        if ((position - item.Center()).sqrMagnitude < reach * reach)
            return true;
        // Two hands side by side aren't a swap, so it has to be nearer to the item than to the hand holding it.
        if ((position - VRRig.HandPosition(Hand)).magnitude < reach)
            return false;
        foreach (Collider collider in item.colliders)
        {
            if (collider && collider.enabled && !collider.isTrigger && collider is not MeshCollider { convex: false }
                && (collider.ClosestPoint(position) - position).sqrMagnitude < reach * reach)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Things that didn't come from a squeeze, such as something picked up by pointing at it, stay in the hand until the
    /// fingers have closed around them once.
    /// </summary>
    private static void UpdateGrip(Character character, Item item)
    {
        VRController hand = Controller;
        if (VRClimber.IsHolding(Hand) || !character.CanDoInput())
            return;

        if (VRSettings.Grip.Value == GripStyle.Toggle)
        {
            opened |= !hand.Grip.Held;
            if (opened && hand.Grip.Pressed)
                LetGo(character, item, hand);
            return;
        }

        if (hand.Grip.Held)
            closed = true;
        else if (closed)
            LetGo(character, item, hand);
    }

    private static void LetGo(Character character, Item item, VRController hand)
    {
        closed = opened = false;
        item.CancelUsePrimary();
        item.CancelUseSecondary();
        if (VRBackpack.TryStashOnRelease(character, Hand) || UI.VRBelt.TryStore(character, item) || Drop(character, item, hand))
            return;
        // The few things PEAK won't let you drop go back where they came from.
        if (!item.UIData.canDrop && item.UIData.canPocket)
            character.refs.items.EquipSlot(Optionable<byte>.None);
    }

    /// <summary>Opens the hand. Whether that's a drop or a throw is up to how the hand was moving.</summary>
    private static bool Drop(Character character, Item item, VRController hand)
    {
        CharacterItems items = character.refs.items;
        if (items.currentSelectedSlot.IsNone || !item.UIData.canDrop)
            return false;
        byte slotIndex = items.currentSelectedSlot.Value;
        ItemSlot slot = character.player.GetItemSlot(slotIndex);
        if (slot == null || slot.IsEmpty())
            return false;

        hand.GetThrow(out Vector3 velocity, out Vector3 spin);
        // Cactus and the like only come off with a proper swing.
        StickyItemComponent sticky = character.data.currentStickyItem;
        if (sticky && velocity.magnitude < StickyThrowSpeed * sticky.throwChargeRequirement)
            return false;

        spin = VRRig.DirectionToWorld(spin);
        Vector3 position = item.transform.position;
        // The far end of a long item moves faster than the hand does when the wrist flicks.
        velocity = VRRig.DirectionToWorld(velocity) * VRRig.Scale + Vector3.Cross(spin, item.Center() - VRHands.Palm(Hand));
        velocity = Vector3.ClampMagnitude(velocity, item.UIData.canThrow && item is not Backpack ? MaxThrowSpeed : MaxPlaceSpeed) + VRRig.Velocity;

        position = VRBody.OutOfRock(character, position, 0.08f);
        items.photonView.RPC("DropItemRpc", RpcTarget.All, 0f, slotIndex, position, velocity, item.transform.rotation, slot.data, false);
        Spin(character, spin);
        items.throwChargeLevel = 0f;
        items.pressedDrop = false;
        items.EquipSlot(Optionable<byte>.None);
        Haptics.Pulse(hand, Mathf.Clamp(velocity.magnitude * 0.08f, 0.1f, 0.5f), 0.04f);
        return true;
    }

    /// <summary>PEAK's message has no room for spin, but the host creates the item, so a host can still add it.</summary>
    private static void Spin(Character character, Vector3 spin)
    {
        if (!PhotonNetwork.IsMasterClient)
            return;
        foreach (Item item in Item.ALL_ITEMS)
        {
            if (item && item.rig && item.itemState == ItemState.Ground && item.lastThrownCharacter == character && item.lastThrownTime == Time.time)
                item.rig.angularVelocity = spin;
        }
    }

    /// <summary>
    /// Where an item goes in the player's hand: the way they grabbed it, or with PEAK's spot in the palm and the item
    /// pointing where they aim.
    /// </summary>
    public static bool TryGetHeldPose(Item item, out Vector3 position, out Quaternion rotation)
    {
        rotation = VRRig.ToWorld(Controller.AimRotation);
        position = VRHands.Palm(Hand);
        if (item == null)
            return false;
        if (grasp != null)
            rotation *= grasp.Rotation;
        position -= rotation * HeldPoint(item);
        return true;
    }

    /// <summary>The part of the held item that sits in the palm, measured from the item without its rotation.</summary>
    public static Vector3 HeldPoint(Item item) =>
        grasp != null
            ? Vector3.Scale(grasp.Point, item.transform.lossyScale)
            : GripPoint(item, Hand == 0, ScoutRig.For(Character.localCharacter), VRHands.PalmOffset * VRRig.Scale);

    /// <summary>Lets the item glide into the hand from where it was, instead of blinking there.</summary>
    private static void Fly(Pose from)
    {
        flightFrom = from;
        flightStart = Time.time;
        float distance = (from.position - VRHands.Palm(Hand)).magnitude / VRRig.Scale;
        flightTime = Mathf.Clamp(distance * FlightPerMetre, ShortestFlight, LongestFlight);
    }

    /// <summary>
    /// The part of an item that belongs in the palm, measured from the item. Every PEAK item marks where the scout's
    /// wrists go on it, so the palm is a little further along the fingers from there.
    /// </summary>
    public static Vector3 GripPoint(Item item, bool leftHand, ScoutRig rig, float palmOffset)
    {
        bool left = leftHand && !item.rightHandOnly;
        Transform anchor = item.transform.Find(left ? "Hand_L" : "Hand_R");
        if (!anchor)
            return Vector3.zero;
        Vector3 point = Vector3.Scale(anchor.localPosition, item.transform.lossyScale);
        if (rig != null)
            point += anchor.localRotation * rig.Arms[left ? 0 : 1].FingersLocal * palmOffset;
        return point;
    }

    /// <summary>
    /// Stops a held item from bumping into anything. PEAK holds items out in front of the body and lets physics carry
    /// them, but a real hand can put one anywhere, including inside its owner or the ground, and it would rattle around
    /// trying to get out. PEAK resets all of this itself when the item is dropped.
    /// </summary>
    public static void Carry(Item item)
    {
        if (item.rig.excludeLayers.value != ~0)
            item.rig.excludeLayers = ~0;
        // Or Unity would keep sliding it back towards where physics last saw it.
        if (item.rig.interpolation != RigidbodyInterpolation.None)
            item.rig.interpolation = RigidbodyInterpolation.None;
    }

    /// <summary>Pins the item to the hand after physics and animation have had their say.</summary>
    public static void PlaceHeldItem(Character character)
    {
        Item item = character.data.currentItem;
        Refresh(item);
        if (!VRRig.InBody || !TryGetHeldPose(item, out Vector3 position, out Quaternion rotation))
            return;

        Carry(item);
        float arrived = (Time.time - flightStart) / Mathf.Max(flightTime, 0.01f);
        if (arrived < 1f)
        {
            arrived = Utils.SmoothStep01(arrived);
            position = Vector3.Lerp(flightFrom.position, position, arrived);
            rotation = Quaternion.Slerp(flightFrom.rotation, rotation, arrived);
        }
        item.transform.SetPositionAndRotation(position, rotation);
        if (item.rig.isKinematic)
            return;
        item.rig.linearVelocity = VRRig.DirectionToWorld(Controller.Velocity) * VRRig.Scale + VRRig.Velocity;
        item.rig.angularVelocity = Vector3.zero;
    }
}
