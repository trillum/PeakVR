using PeakVR.XR;
using UnityEngine;

namespace PeakVR.Game;

/// <summary>
/// Picking things up and using them. Reach for something and squeeze the grip, or press the interact button. A hand can
/// reach as far as PEAK lets any player reach, so nobody has to kneel down for every suitcase.
/// </summary>
public static class VRInteraction
{
    private const float TouchRadius = 0.16f;
    /// <summary>Holding a grip to open luggage shouldn't fail because the hand drifted a little.</summary>
    private const float KeepRadius = 0.6f;
    /// <summary>How far off a hand can point and still reach something, in degrees.</summary>
    private const float ReachCone = 15f;
    private const float KeepCone = 21f;

    private static readonly IInteractible[] Touched = new IInteractible[2];
    /// <summary>What the hand would take is out of arm's reach, so it has to come to the hand.</summary>
    private static readonly bool[] Far = new bool[2];
    private static readonly Collider[] FarOverlaps = new Collider[128];
    private static readonly Collider[] Overlaps = new Collider[48];

    private static int touchedFrame = -10;
    private static int gripHand = -1;
    private static bool gripPressed;
    private static bool gripReleased;
    private static IInteractible gripTarget;
    /// <summary>PEAK ignores anyone who grabs an item right after switching, so the press waits until it will listen.</summary>
    private static bool gripWaiting;
    private static bool gripFar;

    // Grips the backpack has used up, which mean nothing else until they're let go.
    private static readonly bool[] Spent = new bool[2];

    /// <summary>True when this hand's grip is picking something up, so it shouldn't grab rock or throw as well.</summary>
    public static bool GripTaken(int hand) => gripHand == hand || Spent[hand] || VRBackpack.IsUsing(hand);

    /// <summary>Makes this hand's grip mean nothing until it's let go of.</summary>
    public static void Spend(int hand) => Spent[hand] = true;

    /// <summary>What this hand would pick up or open if its grip was squeezed now, or null.</summary>
    public static IInteractible TouchedBy(int hand) =>
        touchedFrame >= Time.frameCount - 2 && gripHand != hand && !Spent[hand] && Exists(Touched[hand]) ? Touched[hand] : null;

    /// <summary>True when the interactable came from pointing rather than touching.</summary>
    public static bool Pointing { get; private set; }

    /// <summary>Decides what each grip press means. Runs before the climber looks at the grips.</summary>
    public static void Tick(Character character)
    {
        for (int hand = 0; hand < 2; hand++)
            Spent[hand] &= VRInput.Get(hand).Grip.Held;
        VRBackpack.Tick(character);

        gripPressed = gripReleased = false;
        if (gripHand >= 0)
        {
            bool held = VRInput.Get(gripHand).Grip.Held;
            // Something that got picked up is gone from the world. The fingers may stay closed around it, but that
            // mustn't keep the other hand from doing anything.
            if (!held || !Exists(gripTarget))
            {
                Spent[gripHand] = held;
                gripReleased = true;
                gripHand = -1;
                gripTarget = null;
                gripWaiting = false;
            }
        }
        if (gripWaiting && !TooSoon(character))
        {
            gripWaiting = false;
            gripPressed = true;
        }

        // Nothing is looked up while a menu is open, so whatever was touched before it is out of date.
        if (touchedFrame < Time.frameCount - 2)
            return;
        for (int hand = 0; hand < 2; hand++)
        {
            if (hand == gripHand || !VRInput.Get(hand).Grip.Pressed || VRClimber.IsHolding(hand) || Spent[hand])
                continue;
            if (VRItems.TryPass(character, hand))
            {
                Spent[hand] = true;
                continue;
            }
            // Closing a hand that already has something in it is about that, not about whatever is behind it.
            if (VRItems.IsIn(hand))
                continue;
            if (UI.VRBelt.TryTake(character, hand))
            {
                VRItems.Expect(hand);
                Spent[hand] = true;
                continue;
            }
            if (VRBackpack.IsUsing(hand) || VRBackpack.TryGrip(character, hand, Touched[hand]))
            {
                Spent[hand] = true;
                continue;
            }
            // PEAK can only interact with one thing at a time, and has to see the button come up in between.
            if (gripHand >= 0 || gripReleased || !Exists(Touched[hand]))
                continue;
            gripHand = hand;
            gripTarget = Touched[hand];
            gripFar = Far[hand];
            gripWaiting = gripTarget is (Item or FakeItem) && TooSoon(character);
            gripPressed = !gripWaiting;
            Expect(hand, byGrip: true);
            Haptics.Pulse(VRInput.Get(hand), 0.4f, 0.04f);
            return;
        }
    }

    /// <summary>Tells the hand that what it's reaching for is on its way.</summary>
    private static void Expect(int hand, bool byGrip)
    {
        if (Touched[hand] is Item item)
            VRItems.Expect(hand, item, Far[hand], byGrip);
        else if (Touched[hand] is FakeItem fake)
            VRItems.Expect(hand, fake, byGrip);
    }

    private static bool TooSoon(Character character) => character.refs.items.lastEquippedSlotTime + 0.26f > Time.time;

    public static void ApplyTo(CharacterInput input)
    {
        // The interact button brings things to whichever hand was reaching for them, and they stay there without a grip.
        if (input.interactWasPressed && gripHand < 0 && touchedFrame >= Time.frameCount - 2 && chosen >= 0 && Exists(Touched[chosen]))
            Expect(chosen, byGrip: false);
        input.interactWasPressed |= gripPressed;
        input.interactIsPressed |= gripHand >= 0 && !gripWaiting;
        input.interactWasReleased |= gripReleased && !input.interactIsPressed;
    }

    /// <summary>The hand whose find PEAK is being told about, or -1.</summary>
    private static int chosen = -1;

    /// <summary>Things within reach beat things being pointed at. Returns false to fall back to pointing.</summary>
    public static bool TryFindTouched(Character character, out IInteractible result)
    {
        result = null;
        chosen = -1;
        touchedFrame = Time.frameCount;
        // Carrying a friend, the only thing there is to do is put them down, and PEAK finds that by itself.
        if (character.data.carriedPlayer)
        {
            Touched[0] = Touched[1] = null;
            Pointing = true;
            return false;
        }

        for (int hand = 0; hand < 2; hand++)
        {
            bool wasTouching = Exists(Touched[hand]) && !Far[hand];
            IInteractible near = VRClimber.IsHolding(hand) ? null : FindNear(character, hand);
            if (near != null)
            {
                Touched[hand] = near;
                Far[hand] = false;
                if (!wasTouching && gripHand < 0)
                    Haptics.Pulse(VRInput.Get(hand), 0.15f, 0.015f);
                continue;
            }
            // Looking further out costs more, so the hands take turns.
            if (Far[hand] && Exists(Touched[hand]) && Time.frameCount % 2 != hand && CanReachOut(hand) && Suits(character, hand, Touched[hand]))
                continue;
            Touched[hand] = FindFar(character, hand, Far[hand] ? Touched[hand] : null);
            Far[hand] = Touched[hand] != null;
        }

        if (gripHand >= 0)
        {
            float keep = (gripFar ? Reach : 0f) + KeepRadius * VRRig.Scale + 1f;
            if (Exists(gripTarget) && (gripTarget.IsInteractible(character) || IsPacked(gripTarget))
                && (gripTarget.Center() - VRRig.HandPosition(gripHand)).magnitude < keep)
                result = gripTarget;
            else
                result = Touched[gripHand];
        }
        else
        {
            int main = VRItems.UseHand;
            chosen = Touched[main] != null && (!Far[main] || Touched[1 - main] == null || Far[1 - main]) ? main
                : Touched[1 - main] != null ? 1 - main : -1;
            result = chosen >= 0 ? Touched[chosen] : null;
        }

        Pointing = result == null;
        return result != null;
    }

    /// <summary>As far as PEAK lets anyone reach.</summary>
    private static float Reach => Interaction.instance ? Interaction.instance.distance : 2f;

    /// <summary>Whether this hand could take or use this right now.</summary>
    private static bool Suits(Character character, int hand, IInteractible candidate)
    {
        if (IsClimbable(candidate) || !candidate.IsInteractible(character))
            return false;
        return candidate switch
        {
            Backpack => true,
            Item item => VRItems.CanTakeAnother(character, hand) && character.player.HasEmptySlot(item.itemID),
            FakeItem fake => VRItems.CanTakeAnother(character, hand) && fake.realItemPrefab && character.player.HasEmptySlot(fake.realItemPrefab.itemID),
            BackpackOnBackVisuals worn => worn.character != character,
            CharacterInteractible other => other.character != character,
            _ => true
        };
    }

    private static IInteractible FindNear(Character character, int hand)
    {
        if (!VRInput.Get(hand).Tracked || VRBackpack.IsUsing(hand))
            return null;

        // Things sticking out of a backpack are easier to miss than the backpack itself, so they win.
        Item packed = VRBackpack.FindPackedItem(character, hand);
        if (packed)
            return packed;

        Vector3 position = VRRig.HandPosition(hand);
        int count = Physics.OverlapSphereNonAlloc(position, TouchRadius * VRRig.Scale, Overlaps, HelperFunctions.AllPhysical, QueryTriggerInteraction.Collide);
        IInteractible best = null;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            var candidate = Overlaps[i].GetComponentInParent<IInteractible>();
            if (candidate == null || !Suits(character, hand, candidate))
                continue;
            float distance = (candidate.Center() - position).sqrMagnitude;
            if (distance >= bestDistance)
                continue;
            bestDistance = distance;
            best = candidate;
        }
        return best;
    }

    /// <summary>Only an open, empty hand that isn't about to grab rock reaches for things further away.</summary>
    private static bool CanReachOut(int hand)
    {
        VRController controller = VRInput.Get(hand);
        return VRSettings.GrabReach.Value == PeakVR.GrabReach.Far && controller.Tracked && !controller.Grip.Held && !VRItems.IsIn(hand)
               && !VRBackpack.IsUsing(hand) && !VRBody.IsBehindBack(hand) && !VRClimber.ControlsView && !VRClimber.CanGrabWith(hand);
    }

    /// <summary>Finds what the hand is pointing at, a step or so away. What the player is looking at counts for a bit as well.</summary>
    private static IInteractible FindFar(Character character, int hand, IInteractible current)
    {
        if (!CanReachOut(hand))
            return null;

        float range = Reach;
        Vector3 from = VRRig.HandPosition(hand);
        Vector3 forward = VRRig.Aim(VRInput.Get(hand)).rotation * Vector3.forward;
        Vector3 eye = VRRig.Head;
        Vector3 gaze = VRRig.HeadRotation * Vector3.forward;
        int count = Physics.OverlapSphereNonAlloc(from + forward * (range * 0.5f), range * 0.55f, FarOverlaps, HelperFunctions.AllPhysical, QueryTriggerInteraction.Collide);
        IInteractible best = null;
        float bestScore = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            Bounds bounds = FarOverlaps[i].bounds;
            float along = Mathf.Clamp(Vector3.Dot(bounds.center - from, forward), 0f, range);
            Vector3 point = bounds.ClosestPoint(from + forward * along);
            float distance = (point - from).magnitude;
            float angle = distance < 0.01f ? 0f : Vector3.Angle(forward, point - from);
            if (distance > range || angle > KeepCone)
                continue;
            var candidate = FarOverlaps[i].GetComponentInParent<IInteractible>();
            bool same = candidate != null && ReferenceEquals(candidate, current);
            if (candidate is null or BackpackOnBackVisuals || (!same && angle > ReachCone) || !Suits(character, hand, candidate))
                continue;
            float score = angle + distance * 4f + Vector3.Angle(gaze, point - eye) * 0.3f - (same ? 5f : 0f);
            if (score >= bestScore || !InSight(eye, point, candidate))
                continue;
            bestScore = score;
            best = candidate;
        }
        return best;
    }

    /// <summary>Nobody can take things through a mountain.</summary>
    private static bool InSight(Vector3 eye, Vector3 point, IInteractible candidate) =>
        !Physics.Linecast(eye, point, out RaycastHit hit, HelperFunctions.terrainMapMask, QueryTriggerInteraction.Ignore)
        || (hit.point - point).magnitude < 0.2f * VRRig.Scale
        || hit.collider.GetComponentInParent<IInteractible>() == candidate;

    /// <summary>With hand climbing on, ropes, vines and pitons are held rather than clicked.</summary>
    public static bool IsClimbable(IInteractible interactible) =>
        VRSettings.HandClimbing && interactible is (RopeSegment or JungleVine or ClimbHandle);

    /// <summary>PEAK is generous about what counts as looking at something. A hand has to really be reaching for it.</summary>
    public static bool NeedsTouch(IInteractible interactible) =>
        interactible is (Item or FakeItem or BackpackOnBackVisuals) && !IsStuckToMe(interactible);

    /// <summary>Cactus on your own back is hard to reach, so that can still be pulled off by looking for it.</summary>
    private static bool IsStuckToMe(IInteractible interactible) =>
        interactible is Item item && item.TryGetComponent(out StickyItemComponent sticky) && sticky.stuckToCharacter
        && sticky.stuckToCharacter == Character.localCharacter;

    private static bool IsPacked(IInteractible interactible) => interactible is Item { itemState: ItemState.InBackpack };

    private static bool Exists(IInteractible interactible) => interactible is Object unityObject && unityObject;
}
