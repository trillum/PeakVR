using System;
using PeakVR.XR;
using Photon.Pun;
using UnityEngine;
using Zorro.Core;

namespace PeakVR.Game;

/// <summary>
/// Hand-over-hand climbing. A gripped hand is fixed to the world, so moving the hand moves the player instead, with all
/// the weight of <see cref="HangingBody"/>.
/// PEAK's own climbing state is kept in step, which is what makes stamina, achievements and other players work.
/// </summary>
public static class VRClimber
{
    private enum HoldKind { Rock, Rope, Vine, Handle }

    private sealed class Hold
    {
        public HoldKind Kind;
        /// <summary>Where the real hand counts as being. Starts at the hand itself so gripping never jolts the view.</summary>
        public Vector3 Anchor;
        /// <summary>The spot being held, as far as PEAK knows.</summary>
        public Vector3 Base;
        /// <summary>The same spot where the player sees it, which on a rope swings about.</summary>
        public Vector3 Point;
        public Vector3 Normal;
        public ClimbModifierSurface Modifier;
        public Transform Surface;
        public Vector3 SurfaceLocal;
        public Rope Rope;
        public JungleVine Vine;
        public ClimbHandle Handle;
        public float Percent;
        public int Order;
    }

    // Distances are in real metres and multiplied by the rig's scale.
    private const float RockReach = 0.16f;
    private const float RopeReach = 0.22f;
    /// <summary>Real hands go through virtual rock, so a hand this far inside still counts as touching it.</summary>
    private const float MaxHandDepth = 0.35f;
    private const float LateGrabWindow = 0.25f;
    private const float HeadRadius = 0.14f;
    private const float KneeRoom = 0.45f;
    private const float Gravity = 9.81f;
    private const float MaxFling = 5.5f;
    private const float FlightTime = 1.1f;
    private const float LungeSpeed = 4.8f;
    private const float SideLift = 2.2f;
    /// <summary>The same as PEAK's.</summary>
    private const float LungeCooldown = 1f;
    private const float MantleTime = 0.5f;
    private const float MantleHeadAbove = 0.45f;
    private const float MantleMinPull = 0.25f;
    private const float ExhaustedGripTime = 2.5f;
    private const float OneHandStaminaCost = 1.5f;
    /// <summary>Faster than this, catching a hold would jerk the view too hard.</summary>
    private const float MaxCatch = 5f;
    /// <summary>How hard kicking the legs with the stick swings the body.</summary>
    private const float Kick = 2.5f;
    // Sliding down on purpose. PEAK's is faster still, which is a lot when it's your own head.
    private const float SlideSpeed = 4f;
    private const float SlideStart = 6f;
    private const float SlideBrake = 14f;

    private static readonly Hold[] Holds = new Hold[2];
    private static readonly bool[] WantsGrip = new bool[2];
    private static readonly float[] GripPressedAt = { -10f, -10f };
    private static readonly bool[] NearHold = new bool[2];
    private static readonly Collider[] Overlaps = new Collider[32];
    private static readonly Vector3[] ProbeDirections = BuildProbeDirections();

    private static int grabCount;
    private static float lastClimbStart = -10f;
    private static float exhaustedFor;
    private static float lowestHead;
    private static float vineSyncTimer;
    private static bool supported;
    private static bool lungeWanted;
    private static bool slideWanted;
    private static float slideSpeed;

    private static readonly HangingBody Body = new();
    private static Vector3 lastHandOrigin;
    private static bool handOriginValid;
    private static Vector3 climbVelocity;
    private static Vector3 previousHead;

    private static float flightLeft;
    private static Vector3 flightVelocity;
    private static Vector3 flightPosition;
    private static int blockedSteps;

    private static float mantleProgress = -1f;
    private static Vector3 mantleFrom;
    private static Vector3 mantleLedge;

    public static bool Holding => Holds[0] != null || Holds[1] != null;
    public static bool Mantling => mantleProgress >= 0f;

    /// <summary>True while the hands, rather than the scout's body, decide where the view is.</summary>
    public static bool ControlsView => Holding || Mantling;

    public static float ArtificialSpeed =>
        Mantling ? 1f : (Body.SwingVelocity.magnitude + slideSpeed + (Primary?.Kind == HoldKind.Vine ? Mathf.Abs(vineSpeed) : 0f)) / VRRig.Scale;

    private static float vineSpeed;

    public static bool IsHolding(int hand) => Holds[hand] != null;
    public static bool CanGrabWith(int hand) => NearHold[hand];

    /// <summary>Where to draw a gripping hand.</summary>
    public static bool TryGetHoldPoint(int hand, out Vector3 point, out Vector3 normal)
    {
        Hold hold = Holds[hand];
        point = hold?.Point ?? default;
        normal = hold?.Normal ?? default;
        return hold != null;
    }

    /// <summary>The newest hold decides whether PEAK thinks this is rock, a rope, a vine or a piton.</summary>
    private static Hold Primary
    {
        get
        {
            Hold left = Holds[0], right = Holds[1];
            if (left == null || right == null)
                return left ?? right;
            return left.Order > right.Order ? left : right;
        }
    }

    private static int HeldCount => (Holds[0] != null ? 1 : 0) + (Holds[1] != null ? 1 : 0);

    /// <summary>Reads the grips. Runs before PEAK's own character update.</summary>
    public static void Tick(Character character)
    {
        CharacterData data = character.data;
        // Only counts for frames where PEAK is taking input at all.
        slideWanted = false;
        if (!VRSettings.HandClimbing || !CanUseHands(character))
        {
            if (ControlsView)
                DropEverything(character);
            return;
        }

        // Something else ended the climb: a fall, a warp, a friend, a lost rope.
        if (Holding && !Mantling && !StateMatches(character, Primary))
            ClearHolds();
        else if (!ControlsView && (data.isClimbing || data.isRopeClimbing || data.isVineClimbing || data.currentClimbHandle))
            character.refs.climbing.StopAnyClimbing();

        if (Mantling)
            return;

        for (int hand = 0; hand < 2; hand++)
            UpdateGrip(character, hand);

        if (!Holding)
            return;

        if (lungeWanted && !character.OutOfStamina() && character.data.sinceClimbJump > LungeCooldown)
        {
            lungeWanted = false;
            Lunge(character);
            return;
        }
        lungeWanted = false;

        SpendStamina(character);
        TryMantle(character);
    }

    /// <summary>
    /// While hanging, the stick swings you or slides you down and the jump button leaps, so PEAK mustn't also walk or jump
    /// with them.
    /// </summary>
    public static void ApplyTo(Character character, CharacterInput input)
    {
        if (!ControlsView)
            return;

        // PEAK hammers in pitons with the secondary button. Here it's the trigger of whichever hand is free.
        int free = Holds[0] == null ? 0 : Holds[1] == null ? 1 : -1;
        if (free >= 0 && character.data.isClimbing && character.data.climbingSpikeCount > 0)
        {
            ButtonState trigger = VRInput.Get(free).Trigger;
            input.useSecondaryWasPressed = trigger.Pressed;
            input.useSecondaryIsPressed = trigger.Held;
            input.useSecondaryWasReleased = trigger.Released;
        }

        lungeWanted |= input.jumpWasPressed;
        // PEAK slides down a wall when the stick is pulled down. Holding the stick clicked in works too, and on ropes
        // that's the only way, because there the stick is for swinging.
        Vector2 stick = VRInput.Left.Stick;
        bool pulledDown = Primary?.Kind == HoldKind.Rock && stick.y < -0.6f && Mathf.Abs(stick.x) < 0.5f;
        slideWanted = Holding && (pulledDown || VRInput.Left.StickClick.Held);
        input.jumpWasPressed = input.jumpIsPressed = false;
        input.sprintWasPressed = input.sprintToggleWasPressed = input.sprintIsPressed = input.sprintToggleIsPressed = false;
        input.movementInput = Vector2.zero;
        input.crouchIsPressed = input.crouchWasPressed = input.crouchToggleWasPressed = false;
    }

    private static bool CanUseHands(Character character)
    {
        CharacterData data = character.data;
        return VRRig.InBody && !data.dead && !data.passedOut && !data.fullyPassedOut && data.currentRagdollControll > 0.4f
               && !data.carrier && !data.carrierCondor && !character.warping;
    }

    private static void UpdateGrip(Character character, int hand)
    {
        VRController controller = VRInput.Get(hand);
        bool pressed = controller.Grip.Pressed && !VRInteraction.GripTaken(hand);

        if (VRSettings.Grip.Value == GripStyle.Toggle)
        {
            if (pressed)
                WantsGrip[hand] = Holds[hand] == null;
            // A toggled grip that never found anything shouldn't stay armed.
            else if (Holds[hand] == null && Time.time - GripPressedAt[hand] > LateGrabWindow)
                WantsGrip[hand] = false;
        }
        else
        {
            WantsGrip[hand] = controller.Grip.Held;
        }

        if (pressed)
            GripPressedAt[hand] = Time.time;

        if (Holds[hand] != null)
        {
            if (!WantsGrip[hand])
                Release(character, hand);
            return;
        }

        if (!controller.Tracked)
        {
            NearHold[hand] = false;
            return;
        }

        bool trying = WantsGrip[hand] && Time.time - GripPressedAt[hand] <= LateGrabWindow;
        // Feeling around for holds is only for the haptic tick, so it can run at a third of the frame rate.
        if (!trying && Time.frameCount % 3 != hand)
            return;

        bool found = TryFindHold(character, hand, out Hold hold);
        if (trying && found)
        {
            Grab(character, hand, hold);
            return;
        }

        if (found && !NearHold[hand] && !controller.Grip.Held)
            Haptics.Pulse(controller, 0.12f, 0.01f);
        NearHold[hand] = found;
    }

    private static void Grab(Character character, int hand, Hold hold)
    {
        bool first = !Holding;
        Vector3 speed = flightLeft > 0f ? flightVelocity : character.data.avarageVelocity;

        hold.Order = ++grabCount;
        Holds[hand] = hold;
        GripPressedAt[hand] = -10f;

        if (!EnterState(character, hold))
        {
            Holds[hand] = null;
            return;
        }

        flightLeft = 0f;
        lungeWanted = false;
        float jolt = 0f;
        if (first)
        {
            supported = IsSupported();
            // Catching a hold mid-jump takes the shock in your arms and swings you on through.
            Vector3 caught = supported ? Vector3.zero : Vector3.ClampMagnitude(speed, MaxCatch * VRRig.Scale);
            jolt = caught.magnitude / (MaxCatch * VRRig.Scale);
            Body.Catch(caught);
            slideSpeed = 0f;
            exhaustedFor = 0f;
            previousHead = VRRig.Head;
            lowestHead = previousHead.y;
        }
        if (hold.Kind == HoldKind.Rope && !(RopeSwing.Held && RopeSwing.Rope == hold.Rope))
            RopeSwing.Take(hold.Rope, hold.Percent, Body);

        Rebase();
        Haptics.Pulse(VRInput.Get(hand), 0.6f + 0.4f * jolt, 0.05f + 0.1f * jolt);
    }

    private static void Release(Character character, int hand)
    {
        Hold last = Holds[hand];
        Holds[hand] = null;
        WantsGrip[hand] = false;

        if (Holding)
        {
            if (!HoldsRope())
                RopeSwing.LetGo();
            Rebase();
            if (!StateMatches(character, Primary))
                EnterState(character, Primary);
            return;
        }

        // Weight keeps going the way it was going.
        Vector3 fling = Body.Velocity;
        RopeSwing.LetGo();
        LeaveState(character, last);
        // Letting go gently should simply drop you.
        if (!supported && fling.magnitude > 0.8f * VRRig.Scale)
            StartFlight(character, Vector3.ClampMagnitude(fling, MaxFling * VRRig.Scale));
    }

    /// <summary>
    /// PEAK's dash: throws you along the wall the way the stick is pushed, or straight up without it, for reaching holds
    /// that arms alone can't. Squeeze a grip to catch the next one.
    /// </summary>
    private static void Lunge(Character character)
    {
        Hold hold = Primary;
        if (hold.Kind == HoldKind.Rock)
            character.refs.view.RPC("RPCA_ClimbJump", RpcTarget.All);

        ClearHolds();
        LeaveState(character, hold);

        Vector2 stick = VRInput.Left.Stick;
        Vector3 direction = Vector3.up * LungeSpeed;
        if (stick.magnitude > 0.35f)
        {
            // Along the wall that was being held, or along the way the player faces if it's more of a floor or a rope.
            Vector3 away = hold.Kind == HoldKind.Rock ? hold.Normal.Flat() : Vector3.zero;
            if (away.magnitude < 0.3f)
                away = (VRRig.HeadRotation * Vector3.back).Flat();
            Vector3 right = Vector3.Cross(away, Vector3.up).normalized;
            // Facing away from the wall, left and right swap over.
            if (Vector3.Dot(right, VRRig.HeadRotation * Vector3.right) < 0f)
                right = -right;
            direction = (Vector3.up * stick.y + right * stick.x).normalized * LungeSpeed;
            // Enough lift for a sideways one not to turn straight into a fall.
            direction += Vector3.up * (SideLift * Mathf.Abs(stick.normalized.x));
        }
        StartFlight(character, direction * VRRig.Scale);
        Haptics.PulseBoth(0.5f, 0.08f);
    }

    private static void ClearHolds()
    {
        Holds[0] = Holds[1] = null;
        RopeSwing.LetGo();
        slideSpeed = 0f;
        WantsGrip[0] = WantsGrip[1] = false;
        handOriginValid = false;
        climbVelocity = Vector3.zero;
        mantleProgress = -1f;
    }

    private static void DropEverything(Character character)
    {
        ClearHolds();
        flightLeft = 0f;
        character.refs.climbing.StopAnyClimbing();
    }

    /// <summary>Re-reads where the hands are, so gaining or losing a hold never shifts the view.</summary>
    private static void Rebase()
    {
        for (int hand = 0; hand < 2; hand++)
        {
            if (Holds[hand] != null)
                Holds[hand].Anchor = VRRig.HandPosition(hand) - Body.Offset;
        }
        handOriginValid = false;
    }

    private static bool HoldsRope() => Holds[0]?.Kind == HoldKind.Rope || Holds[1]?.Kind == HoldKind.Rope;

    /// <summary>Turning with the stick swings the hands round the player, which mustn't count as pulling.</summary>
    public static void Turned() => handOriginValid = false;

    #region PEAK's climbing state

    private static bool StateMatches(Character character, Hold hold) => hold.Kind switch
    {
        HoldKind.Rock => character.data.isClimbing,
        HoldKind.Rope => character.data.isRopeClimbing && character.data.heldRope == hold.Rope,
        HoldKind.Vine => character.data.isVineClimbing && character.data.heldVine == hold.Vine,
        _ => character.data.currentClimbHandle == hold.Handle
    };

    private static bool EnterState(Character character, Hold hold)
    {
        if (StateMatches(character, hold))
            return true;

        character.refs.climbing.StopAnyClimbing();
        character.refs.items.EquipSlot(Optionable<byte>.None);
        PhotonView view = character.refs.view;
        switch (hold.Kind)
        {
            case HoldKind.Rock:
                lastClimbStart = Time.time;
                // PEAK charges for how far above the scout this is, and expects the wall in front of its chest, not its hands.
                Vector3 chest = VRRig.InBody ? BodyTarget : character.TorsoPos();
                bool faced = Physics.Raycast(chest, -hold.Normal, out RaycastHit wall, 2f * VRRig.Scale, HelperFunctions.terrainMapMask, QueryTriggerInteraction.Ignore);
                view.RPC("StartClimbRpc", RpcTarget.All, faced ? wall.point : hold.Point, faced ? wall.normal : hold.Normal);
                break;
            case HoldKind.Rope:
                int segment = Mathf.RoundToInt(hold.Percent * (hold.Rope.SegmentCount - 1));
                view.RPC("GrabRopeRpc", RpcTarget.All, hold.Rope.GetComponentInParent<PhotonView>(), segment);
                break;
            case HoldKind.Vine:
                view.RPC("GrabVineRpc", RpcTarget.All, hold.Vine.GetComponent<PhotonView>(), hold.Vine.GetIndexFromPercentage(hold.Percent));
                break;
            case HoldKind.Handle:
                hold.Handle.view.RPC("RPCA_Hang", RpcTarget.All, view);
                break;
        }
        return StateMatches(character, hold);
    }

    private static void LeaveState(Character character, Hold hold)
    {
        climbVelocity = Vector3.zero;
        handOriginValid = false;
        if (StateMatches(character, hold))
            character.refs.climbing.StopAnyClimbing();
    }

    private static void SpendStamina(Character character)
    {
        CharacterData data = character.data;
        CharacterClimbing climbing = character.refs.climbing;
        Hold hold = Primary;
        float dt = Time.deltaTime;
        float up = Mathf.Max(climbVelocity.y, 0f);
        float down = Mathf.Max(-climbVelocity.y, 0f);
        float sideways = climbVelocity.Flat().magnitude;
        float cost;

        switch (hold.Kind)
        {
            case HoldKind.Handle:
                cost = 0f;
                break;
            case HoldKind.Rope:
                CharacterRopeHandling rope = character.refs.ropeHandling;
                float ropeEffort = Mathf.Clamp(up / Mathf.Max(rope.climbSpeed * rope.climbSpeedMod, 0.1f), 0f, 2f);
                cost = Mathf.Lerp(rope.staminaUsage, rope.staminaUsageUp, ropeEffort) * Mathf.Max(ropeEffort, 1f);
                break;
            case HoldKind.Vine:
                CharacterVineClimbing vine = character.refs.vineClimbing;
                bool moving = !vine.Sliding() && climbVelocity.magnitude > 0.2f * VRRig.Scale;
                cost = moving ? vine.staminaUsage : 0.005f;
                break;
            default:
                // Costs the same stamina per metre as PEAK's own climbing, however fast you go.
                float nativeSpeed = Mathf.Max(climbing.climbSpeed * climbing.climbSpeedMod, 0.1f);
                float effort = Mathf.Min((Mathf.Max(up, sideways) + down / 3f) / nativeSpeed, 2f);
                float minimum = climbing.minStaminaUsage * climbing.climbingStamMinimumMultiplier;
                if (HeldCount == 1)
                    minimum *= OneHandStaminaCost;
                cost = Mathf.Max(climbing.maxStaminaUsage * effort, minimum);
                if (!data.staticClimbCost)
                    cost *= climbing.GetAngleUsage();
                cost *= data.staminaMod;
                if (data.climbMod)
                    cost *= data.climbMod.staminaUsageMultiplier;
                climbing.climbingStamMinimumMultiplier = 1f;
                climbing.TestAchievement();
                break;
        }

        // Standing on something with a hand on the wall is resting.
        if (!supported && cost > 0f)
            character.UseStamina(cost * dt);

        exhaustedFor = character.OutOfStamina() && !supported && hold.Kind != HoldKind.Handle ? exhaustedFor + dt : 0f;
        if (exhaustedFor <= 0f)
            return;

        for (int hand = 0; hand < 2; hand++)
        {
            if (Holds[hand] != null)
                Haptics.Pulse(VRInput.Get(hand), 0.15f + 0.35f * exhaustedFor / ExhaustedGripTime, 0.03f);
        }

        float limit = hold.Kind == HoldKind.Rock ? ExhaustedGripTime : 0.5f;
        if (exhaustedFor < limit)
            return;
        ClearHolds();
        LeaveState(character, hold);
    }

    #endregion

    #region Finding holds

    private static bool TryFindHold(Character character, int hand, out Hold hold)
    {
        // On rock, the hand that counts is the one the player can see, which stops at the surface.
        bool found = TryFindGrabbable(character, VRRig.HandPosition(hand), out hold) || TryFindRock(character, VRHands.Palm(hand), out hold);
        if (found)
            hold.Base = hold.Kind == HoldKind.Rope ? hold.Rope.climbingAPI.GetPosition(hold.Percent) : hold.Point;
        return found;
    }

    private static bool TryFindGrabbable(Character character, Vector3 position, out Hold hold)
    {
        hold = null;
        float best = float.MaxValue;
        // PEAK's own copy of a swinging rope is still hanging straight down, so touching that one doesn't count.
        Rope swinging = RopeSwing.Rope;
        if (swinging && swinging.isClimbable && !character.OutOfStamina())
        {
            Hold candidate = RopeHold(swinging, position);
            float distance = (candidate.Point - position).magnitude;
            if (distance < RopeReach * VRRig.Scale)
            {
                hold = candidate;
                best = distance * distance;
            }
        }

        int count = Physics.OverlapSphereNonAlloc(position, RopeReach * VRRig.Scale, Overlaps, HelperFunctions.AllPhysical, QueryTriggerInteraction.Collide);
        for (int i = 0; i < count; i++)
        {
            Collider collider = Overlaps[i];
            Hold candidate = null;

            if (collider.GetComponentInParent<ClimbHandle>() is { } handle && handle)
            {
                if (!handle.hanger || handle.hanger == character)
                    candidate = new Hold { Kind = HoldKind.Handle, Handle = handle, Point = handle.transform.position, Normal = -handle.transform.forward };
            }
            else if (collider.GetComponentInParent<RopeSegment>() is { } segment && segment && segment.rope)
            {
                Rope rope = segment.rope;
                bool sameRope = character.data.isRopeClimbing && character.data.heldRope == rope;
                if (rope != swinging && (sameRope || segment.IsInteractible(character)))
                    candidate = RopeHold(rope, position);
            }
            else if (collider.GetComponentInParent<JungleVine>() is { } vine && vine)
            {
                bool sameVine = character.data.isVineClimbing && character.data.heldVine == vine;
                if (sameVine || vine.IsInteractible(character))
                {
                    float percent = ClosestPercent(p => vine.GetPosition(p, 1, 1), 50, position);
                    percent = Mathf.Clamp(percent, 0.01f, 0.99f);
                    candidate = new Hold { Kind = HoldKind.Vine, Vine = vine, Percent = percent, Point = vine.GetPosition(percent, 1, 1) };
                }
            }

            if (candidate == null)
                continue;
            float distance = (candidate.Point - position).sqrMagnitude;
            if (distance >= best)
                continue;
            best = distance;
            hold = candidate;
        }

        if (hold != null && hold.Normal == Vector3.zero)
            hold.Normal = (VRRig.Head - hold.Point).Flat().normalized;
        return hold != null;
    }

    private static Hold RopeHold(Rope rope, Vector3 position)
    {
        float percent = ClosestPercent(p => RopeSwing.PointAt(rope, p), rope.SegmentCount, position);
        return new Hold { Kind = HoldKind.Rope, Rope = rope, Percent = percent, Point = RopeSwing.PointAt(rope, percent) };
    }

    private static float ClosestPercent(Func<float, Vector3> position, int samples, Vector3 target)
    {
        float best = 0f, bestDistance = float.MaxValue, step = 1f / Mathf.Max(samples - 1, 1);

        void Scan(float from, float to, float by)
        {
            for (float p = from; p <= to + by * 0.5f; p += by)
            {
                float distance = (position(Mathf.Clamp01(p)) - target).sqrMagnitude;
                if (distance >= bestDistance)
                    continue;
                bestDistance = distance;
                best = Mathf.Clamp01(p);
            }
        }

        Scan(0f, 1f, step);
        float around = best;
        Scan(around - step, around + step, step / 8f);
        return best;
    }

    private static bool TryFindRock(Character character, Vector3 position, out Hold hold)
    {
        hold = null;
        // The same rule PEAK has: with no stamina left, you can't keep catching yourself.
        if (character.OutOfStamina() && Time.time - lastClimbStart < 1f)
            return false;

        float scale = VRRig.Scale;
        float reach = RockReach * scale;
        bool offGround = !character.data.isGrounded || ControlsView;

        // Hands pass through rock, so the surface to grab is the one between the eyes and the hand.
        Vector3 head = VRRig.Head;
        Vector3 arm = position - head;
        if (Physics.Raycast(head, arm.normalized, out RaycastHit hit, arm.magnitude + reach, HelperFunctions.terrainMapMask, QueryTriggerInteraction.Ignore))
        {
            bool close = arm.magnitude - hit.distance < MaxHandDepth * scale;
            if (close && CanGrip(character, hit, offGround))
            {
                hold = RockHold(hit);
                return true;
            }
            if (hit.distance < arm.magnitude)
                return false;
        }

        float best = float.MaxValue;
        foreach (Vector3 direction in ProbeDirections)
        {
            if (!Physics.Raycast(position, direction, out hit, reach, HelperFunctions.terrainMapMask, QueryTriggerInteraction.Ignore)
                || hit.distance >= best || !CanGrip(character, hit, offGround))
                continue;
            best = hit.distance;
            hold = RockHold(hit);
        }
        return hold != null;
    }

    private static Hold RockHold(RaycastHit hit) => new()
    {
        Kind = HoldKind.Rock,
        Point = hit.point,
        Normal = hit.normal,
        Modifier = hit.collider.GetComponent<ClimbModifierSurface>(),
        Surface = hit.collider.transform,
        SurfaceLocal = hit.collider.transform.InverseTransformPoint(hit.point)
    };

    private static bool CanGrip(Character character, RaycastHit hit, bool offGround)
    {
        if (character.refs.climbing.AcceptableGrabAngle(hit.normal, hit.collider))
            return true;

        // PEAK only climbs walls, but hands need the flat top of a ledge too. Not from the ground, or you'd grab the floor.
        float angle = Vector3.Angle(hit.normal, Vector3.up);
        var modifier = hit.collider.GetComponent<ClimbModifierSurface>();
        bool overridden = modifier && !Mathf.Approximately(modifier.OverrideClimbAngle(character, angle), angle);
        return offGround && !overridden && angle <= 50f && hit.point.y > VRRig.Head.y - VRRig.Scale;
    }

    private static Vector3[] BuildProbeDirections()
    {
        var directions = new System.Collections.Generic.List<Vector3>();
        for (int x = -1; x <= 1; x++)
            for (int y = -1; y <= 1; y++)
                for (int z = -1; z <= 1; z++)
                    if (x != 0 || y != 0 || z != 0)
                        directions.Add(new Vector3(x, y, z).normalized);
        return directions.ToArray();
    }

    #endregion

    #region Moving the view

    /// <summary>Works out where the room has to be for the gripping hands to stay where they are.</summary>
    public static Vector3 SolveOrigin(Character character, float dt)
    {
        dt = Mathf.Clamp(dt, 0.0001f, 0.05f);
        if (Mantling)
            return StepMantle(character, dt);

        MoveHolds(character, dt);
        if (!Holding)
            return VRRig.Origin;

        Vector3 handOrigin = Vector3.zero;
        for (int hand = 0; hand < 2; hand++)
        {
            if (Holds[hand] != null)
                handOrigin += Holds[hand].Anchor - (VRRig.HandPosition(hand) - VRRig.Origin);
        }
        handOrigin /= HeldCount;

        Vector3 pull = handOriginValid ? handOrigin - lastHandOrigin : Vector3.zero;
        lastHandOrigin = handOrigin;
        handOriginValid = true;
        climbVelocity = Vector3.Lerp(climbVelocity, pull / dt, Utils.Smooth(12f, dt));

        supported = IsSupported();
        Hang(character, pull, dt);

        Vector3 origin = KeepHeadClear(handOrigin + Body.Offset);
        lowestHead = Mathf.Min(lowestHead, previousHead.y);
        // The hands stay on the rope wherever it has swung to.
        foreach (Hold hold in Holds)
        {
            if (hold?.Kind == HoldKind.Rope)
                hold.Point = hold.Base + RopeSwing.ShiftAt(hold.Rope, hold.Base);
        }
        return origin;
    }

    /// <summary>Lets the player's weight act on whatever they're holding.</summary>
    private static void Hang(Character character, Vector3 pull, float dt)
    {
        bool onRock = false;
        int onRope = 0;
        float rope = 0f, lowest = 0f;
        foreach (Hold hold in Holds)
        {
            onRock |= hold?.Kind == HoldKind.Rock;
            if (hold?.Kind != HoldKind.Rope || hold.Rope != RopeSwing.Rope)
                continue;
            float below = RopeSwing.Below(hold.Base);
            onRope++;
            rope += below;
            lowest = Mathf.Max(lowest, below);
        }
        if (onRope > 0)
            RopeSwing.HoldAt(lowest);

        // Pump the swing with the stick, like kicking your legs. Pulled down on a wall, it's for sliding.
        Vector2 stick = slideWanted ? Vector2.zero : VRInput.Left.Stick;
        Vector3 forward = (VRRig.HeadRotation * Vector3.forward).Flat().normalized;
        Body.Step(new Hang
        {
            Pull = pull,
            Hands = HeldCount,
            Standing = supported,
            Swings = HeldCount == 1 || !onRock,
            Rope = rope / Mathf.Max(onRope, 1),
            Push = (forward * stick.y + Vector3.Cross(Vector3.up, forward) * stick.x) * (Kick * VRRig.Scale),
            Load = character.refs.afflictions.GetCurrentStatus(CharacterAfflictions.STATUSTYPE.Weight),
            Weight = VRSettings.Weight.Value,
            Scale = VRRig.Scale
        }, dt);
    }

    private static Vector3 KeepHeadClear(Vector3 origin)
    {
        float scale = VRRig.Scale;
        float radius = HeadRadius * scale;
        Vector3 offset = VRRig.Head - VRRig.Origin;
        Vector3 wanted = origin + offset;
        Vector3 head = wanted;

        if (Physics.Linecast(previousHead, head, out RaycastHit hit, HelperFunctions.terrainMapMask, QueryTriggerInteraction.Ignore))
            head = hit.point + hit.normal * radius;

        SphereCollider probe = SolidWorld.Probe(radius);
        int count = Physics.OverlapSphereNonAlloc(head, radius, Overlaps, HelperFunctions.terrainMapMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            Transform other = Overlaps[i].transform;
            if (Physics.ComputePenetration(probe, head, Quaternion.identity, Overlaps[i], other.position, other.rotation, out Vector3 direction, out float distance))
                head += direction * distance;
        }

        if (Physics.Raycast(head, Vector3.down, out hit, KneeRoom * scale, HelperFunctions.terrainMapMask, QueryTriggerInteraction.Ignore))
            head.y = hit.point.y + KneeRoom * scale;

        if (Body.Bump(head - wanted) > 1.5f * scale)
            Haptics.PulseBoth(0.4f, 0.05f);

        previousHead = head;
        return head - offset;
    }

    private static bool IsSupported()
    {
        float legs = VRRig.StandingHeight * 1.02f * VRRig.Scale;
        return Physics.Raycast(VRRig.Head, Vector3.down, out RaycastHit hit, legs, HelperFunctions.terrainMapMask, QueryTriggerInteraction.Ignore)
               && Vector3.Angle(hit.normal, Vector3.up) < 50f;
    }

    /// <summary>Carries holds along with whatever they're attached to, and lets tired or slippery grips slide.</summary>
    private static void MoveHolds(Character character, float dt)
    {
        float slip = SlipSpeed(character) + Slide(character, dt);
        CharacterVineClimbing vineClimbing = character.refs.vineClimbing;
        vineSpeed = 0f;
        float vineStep = 0f;
        if (Primary.Kind == HoldKind.Vine && vineClimbing.Sliding())
        {
            // PEAK's vine zipline: grab one at speed and it carries you along.
            vineStep = vineClimbing.slideFactor * Primary.Vine.LengthFactor() * dt * vineClimbing.attachVel;
            vineClimbing.attachVel *= Mathf.Pow(vineClimbing.slideDeceleration, dt / Time.fixedDeltaTime);
        }

        for (int hand = 0; hand < 2; hand++)
        {
            Hold hold = Holds[hand];
            if (hold == null)
                continue;

            if (!TryMoveHold(character, hold, slip * dt, vineStep, out Vector3 point))
            {
                Release(character, hand);
                continue;
            }

            Vector3 delta = point - hold.Base;
            if (hold.Kind == HoldKind.Vine)
                vineSpeed = delta.magnitude / dt;
            hold.Base = hold.Point = point;
            hold.Anchor += delta;
        }

        SyncRopes(character);
    }

    private static float SlipSpeed(Character character)
    {
        float scale = VRRig.Scale;
        float slip = 0f;
        if (exhaustedFor > 0f)
            slip = Mathf.Lerp(0.2f, 2.5f, exhaustedFor / ExhaustedGripTime) * scale;
        if (Primary.Kind == HoldKind.Rock)
        {
            slip += Mathf.Clamp01(character.data.slippy) * 0.5f * character.refs.climbing.climbSpeed;
            if (Primary.Modifier && Primary.Modifier.onlySlideDown)
                slip = Mathf.Max(slip, 1.5f * scale);
        }
        return slip;
    }

    /// <summary>
    /// Sliding down on purpose. Unlike losing your grip, it stops at the end of the rope or the wall instead of dropping you.
    /// </summary>
    private static float Slide(Character character, float dt)
    {
        float scale = VRRig.Scale;
        bool sliding = slideWanted && !supported;
        slideSpeed = Mathf.MoveTowards(slideSpeed, sliding ? SlideSpeed * scale : 0f, (sliding ? SlideStart : SlideBrake) * scale * dt);
        if (slideSpeed <= 0f)
            return 0f;

        // Both hands go together or not at all.
        foreach (Hold hold in Holds)
        {
            if (hold != null && !CanSlide(character, hold, slideSpeed * dt))
                slideSpeed = 0f;
        }
        if (slideSpeed > 0f)
        {
            for (int hand = 0; hand < 2; hand++)
            {
                if (Holds[hand] != null)
                    Haptics.Pulse(VRInput.Get(hand), 0.1f + 0.2f * slideSpeed / (SlideSpeed * scale), 0.03f);
            }
        }
        return slideSpeed;
    }

    private static bool CanSlide(Character character, Hold hold, float distance)
    {
        switch (hold.Kind)
        {
            case HoldKind.Rock:
                return hold.Surface && TrySlideRock(character, hold, hold.Surface.TransformPoint(hold.SurfaceLocal), distance, out _);
            case HoldKind.Rope:
                if (!hold.Rope || !hold.Rope.IsActive())
                    return false;
                float next = hold.Percent + PercentDown(hold.Rope, hold.Percent, distance);
                return next is > 0f and < 1f;
            default:
                return false;
        }
    }

    private static bool TrySlideRock(Character character, Hold hold, Vector3 point, float distance, out RaycastHit hit)
    {
        float scale = VRRig.Scale;
        Vector3 next = point + Vector3.ProjectOnPlane(Vector3.down, hold.Normal).normalized * distance;
        return Physics.Raycast(next + hold.Normal * (0.3f * scale), -hold.Normal, out hit, 0.7f * scale, HelperFunctions.terrainMapMask, QueryTriggerInteraction.Ignore)
               && CanGrip(character, hit, offGround: true);
    }

    private static bool TryMoveHold(Character character, Hold hold, float slip, float vineStep, out Vector3 point)
    {
        point = hold.Base;
        switch (hold.Kind)
        {
            case HoldKind.Rope:
                if (!hold.Rope || !hold.Rope.IsActive())
                    return false;
                hold.Percent = Mathf.Clamp01(hold.Percent + PercentDown(hold.Rope, hold.Percent, slip));
                point = hold.Rope.climbingAPI.GetPosition(hold.Percent);
                return true;

            case HoldKind.Vine:
                if (!hold.Vine)
                    return false;
                hold.Percent += vineStep;
                if (hold.Percent is < 0.01f or > 0.99f)
                {
                    hold.Percent = Mathf.Clamp(hold.Percent, 0.01f, 0.99f);
                    character.refs.vineClimbing.attachVel = 0f;
                }
                point = hold.Vine.GetPosition(hold.Percent, 1, 1);
                return true;

            case HoldKind.Handle:
                if (!hold.Handle || !hold.Handle.gameObject.activeInHierarchy)
                    return false;
                point = hold.Handle.transform.position;
                return true;
        }

        // Unity destroys rock when it crumbles, and the hold goes with it.
        if (!hold.Surface || !hold.Surface.gameObject.activeInHierarchy)
            return false;
        point = hold.Surface.TransformPoint(hold.SurfaceLocal);
        if (slip <= 0f)
            return true;

        if (!TrySlideRock(character, hold, point, slip, out RaycastHit hit))
            return false;

        point = hit.point;
        hold.Normal = hit.normal;
        hold.Surface = hit.collider.transform;
        hold.SurfaceLocal = hold.Surface.InverseTransformPoint(hit.point);
        hold.Modifier = hit.collider.GetComponent<ClimbModifierSurface>();
        return true;
    }

    /// <summary>How much further along a rope is this far down. Ropes can be strung either way up.</summary>
    private static float PercentDown(Rope rope, float percent, float distance) =>
        distance <= 0f ? 0f : -rope.climbingAPI.GetMove() * rope.climbingAPI.UpMult(percent) * distance;

    /// <summary>Tells PEAK, and through it the other players, how far along the rope or vine we are.</summary>
    private static void SyncRopes(Character character)
    {
        Hold hold = Primary;
        if (hold == null)
            return;

        float percent = hold.Percent;
        Hold other = Holds[0] == hold ? Holds[1] : Holds[0];
        if (other != null && other.Kind == hold.Kind && other.Rope == hold.Rope && other.Vine == hold.Vine)
            percent = (percent + other.Percent) * 0.5f;

        if (hold.Kind == HoldKind.Rope)
        {
            // The scout holds a rope at its chest; our hands are above that.
            character.data.ropePercent = Mathf.Clamp01(percent + PercentDown(hold.Rope, percent, 0.4f * VRRig.Scale));
        }
        else if (hold.Kind == HoldKind.Vine)
        {
            character.data.vinePercent = percent;
            vineSyncTimer += Time.deltaTime;
            if (vineSyncTimer < 0.25f)
                return;
            vineSyncTimer = 0f;
            character.refs.view.RPC("RPCA_SyncVineClimb", RpcTarget.Others, percent, character.refs.vineClimbing.attachVel);
        }
    }

    #endregion

    #region Getting up onto a ledge

    private static void TryMantle(Character character)
    {
        float scale = VRRig.Scale;
        Vector3 head = VRRig.Head;
        // Resting a hand on a waist-high rock isn't climbing it. Pulling yourself up is.
        if (head.y - lowestHead < MantleMinPull * scale || character.OutOfStamina())
            return;

        foreach (Hold hold in Holds)
        {
            if (hold is not { Kind: HoldKind.Rock } || !TryFindLedge(hold, head, scale, out Vector3 ledge))
                continue;

            mantleFrom = VRRig.Origin;
            mantleLedge = ledge;
            mantleProgress = 0f;
            Haptics.PulseBoth(0.35f, 0.08f);
            return;
        }
    }

    private static bool TryFindLedge(Hold hold, Vector3 head, float scale, out Vector3 ledge)
    {
        Vector3 inward = -hold.Normal.Flat();
        if (inward.magnitude < 0.3f)
            inward = (hold.Point - head).Flat();
        if (inward.magnitude < 0.01f)
            inward = (VRRig.HeadRotation * Vector3.forward).Flat();
        inward.Normalize();

        for (int i = 0; i < 3; i++)
        {
            Vector3 above = hold.Point + inward * ((0.25f + 0.2f * i) * scale) + Vector3.up * (1.1f * scale);
            if (!Physics.Raycast(above, Vector3.down, out RaycastHit hit, 1.4f * scale, HelperFunctions.terrainMapMask, QueryTriggerInteraction.Ignore))
                continue;

            ledge = hit.point;
            bool standable = Vector3.Angle(hit.normal, Vector3.up) < 45f;
            bool headOver = head.y - ledge.y > MantleHeadAbove * scale;
            if (!standable || !headOver)
                continue;

            bool reachable = !Physics.Linecast(head, ledge + Vector3.up * (0.4f * scale), HelperFunctions.terrainMapMask, QueryTriggerInteraction.Ignore);
            // Crouching room is enough; low caves are part of the mountain.
            bool roomy = !Physics.CheckCapsule(ledge + Vector3.up * (0.35f * scale), ledge + Vector3.up * (0.9f * scale), 0.17f * scale,
                HelperFunctions.terrainMapMask, QueryTriggerInteraction.Ignore);
            if (reachable && roomy)
                return true;
        }

        ledge = default;
        return false;
    }

    private static Vector3 StepMantle(Character character, float dt)
    {
        mantleProgress += dt / MantleTime;
        // Finish with the feet on the ledge and the head over them, wherever the player is in their room.
        Vector3 target = mantleLedge - (VRRig.Neck - VRRig.Origin).Flat();
        float up = Utils.SmoothStep01(mantleProgress * 1.6f);
        float across = Utils.SmoothStep01((mantleProgress - 0.35f) / 0.65f);
        Vector3 origin = Vector3.Lerp(mantleFrom, target, across);
        origin.y = Mathf.Lerp(mantleFrom.y, target.y, up);

        if (mantleProgress >= 1f)
        {
            Hold hold = Primary;
            ClearHolds();
            Body.Reset();
            MoveBody(character, 1f);
            if (hold != null)
                LeaveState(character, hold);
            return target;
        }
        return origin;
    }

    #endregion

    #region Moving the scout's body

    private static Vector3 BodyTarget => VRRig.Neck + Vector3.down * VRRig.TorsoDrop;

    private static void MoveBody(Character character, float share)
    {
        character.refs.ragdoll.HaltBodyVelocity();
        character.refs.ragdoll.MoveAllRigsInDirection((BodyTarget - character.TorsoPos()) * share);
    }

    public static void FixedTick(Character character)
    {
        if (flightLeft > 0f)
            StepFlight(character);
        if (!ControlsView)
            return;

        if (Mantling)
        {
            MoveBody(character, 0.4f);
            return;
        }

        CharacterData data = character.data;
        CharacterClimbing climbing = character.refs.climbing;
        if (!character.OutOfStamina())
            data.sinceGrounded = 0f;

        Vector3 target = BodyTarget;
        UpdateWall(character, target);
        character.refs.movement.ApplyExtraDrag(climbing.climbDrag);
        Vector3 toTarget = target - character.TorsoPos();
        character.AddForce(toTarget * climbing.climbForce);

        // The view can outrun the ragdoll on a hard pull. Other players see the ragdoll, so don't let it fall behind.
        float slack = 0.5f * VRRig.Scale;
        if (toTarget.magnitude > slack)
            character.refs.ragdoll.MoveAllRigsInDirection(toTarget.normalized * ((toTarget.magnitude - slack) * 0.3f));
    }

    /// <summary>Keeps climbPos and climbNormal fresh. PEAK syncs them, and they pose the scout for everyone else.</summary>
    private static void UpdateWall(Character character, Vector3 torso)
    {
        if (Primary.Kind != HoldKind.Rock)
            return;

        CharacterData data = character.data;
        Vector3 normal = Vector3.zero;
        Vector3 point = Vector3.zero;
        int rocks = 0;
        ClimbModifierSurface lastModifier = null;
        data.staticClimbCost = false;
        foreach (Hold hold in Holds)
        {
            if (hold is not { Kind: HoldKind.Rock })
                continue;
            normal += hold.Normal;
            point += hold.Point;
            rocks++;
            if (!hold.Modifier || hold.Modifier == lastModifier)
                continue;
            lastModifier = hold.Modifier;
            data.staticClimbCost |= lastModifier.staticClimbCost;
            // Thorns, ice and the like.
            lastModifier.OnClimb(character);
        }
        data.climbMod = lastModifier;

        normal = normal.Flat();
        normal = normal.magnitude > 0.2f ? normal.normalized : (torso - point / rocks).Flat().normalized;
        if (Physics.Raycast(torso + normal * 0.3f, -normal, out RaycastHit hit, 1.6f, HelperFunctions.terrainMapMask, QueryTriggerInteraction.Ignore))
        {
            data.climbPos = hit.point;
            data.climbNormal = hit.normal;
            data.climbHit = hit;
        }
        else
        {
            data.climbPos = point / rocks + Vector3.down * (0.3f * VRRig.Scale);
            data.climbNormal = normal;
        }
    }

    private static void StartFlight(Character character, Vector3 velocity)
    {
        flightLeft = FlightTime;
        flightVelocity = velocity;
        flightPosition = character.TorsoPos();
        blockedSteps = 0;
        character.data.sinceGrounded = 0f;
    }

    /// <summary>
    /// PEAK's heavy air drag kills a leap within a few steps, so for the first second the arc is ours.
    /// </summary>
    private static void StepFlight(Character character)
    {
        float dt = Time.fixedDeltaTime;
        CharacterData data = character.data;
        Vector3 position = character.TorsoPos();
        float moved = Vector3.Dot(position - flightPosition, flightVelocity.normalized);
        bool firstStep = Mathf.Approximately(flightLeft, FlightTime);
        // At the top of an arc there's hardly any speed, which isn't the same as hitting something.
        bool fast = flightVelocity.magnitude > VRRig.Scale;
        blockedSteps = !firstStep && fast && moved < flightVelocity.magnitude * dt * 0.4f ? blockedSteps + 1 : 0;
        flightPosition = position;
        flightLeft -= dt;

        bool landed = data.isGrounded && flightVelocity.y < 0f;
        if (landed || blockedSteps > 2 || ControlsView || data.isClimbingAnything || data.currentRagdollControll < 0.4f)
        {
            flightLeft = 0f;
            return;
        }

        flightVelocity += Vector3.down * (Gravity * 1.2f * VRRig.Scale * dt);
        Vector3 average = Vector3.zero;
        var parts = character.refs.ragdoll.partList;
        foreach (Bodypart part in parts)
            average += part.Rig.linearVelocity;
        average /= parts.Count;
        foreach (Bodypart part in parts)
            part.Rig.linearVelocity += flightVelocity - average;
    }

    #endregion
}
