using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PeakVR.Game;

/// <summary>One hand, as it is sent between players.</summary>
public struct HandPose
{
    public bool Active;
    /// <summary>The hand is gripping something, so <see cref="Wrist"/> is a fixed place in the world.</summary>
    public bool Anchored;
    /// <summary>In the world when anchored, otherwise measured from between the shoulders.</summary>
    public Vector3 Wrist;
    /// <summary>Forward is where the fingers point and up is out of the palm, whichever hand it is.</summary>
    public Quaternion Rotation;
    /// <summary>How far the fingers are curled, from 0 to 1. The index finger moves on its own.</summary>
    public float Grip, Index;
}

/// <summary>
/// Moves a scout's own arms to where a VR player's hands are. PEAK's arm IK only knows a few poses for holding things and
/// folds up in any other, so this bends the arms itself. The scout stays a physical ragdoll, so they still bump into
/// things. Its head turns exactly as far as the player's does, where PEAK's own animation stops well short. Used for the
/// local VR player and for every other VR player.
/// </summary>
public sealed class ScoutArms
{
    private const float FadeSpeed = 5f;
    private const float Timeout = 1.5f;
    private const float PalmOffset = 0.06f;
    /// <summary>Further than this from where the body faces would be an owl.</summary>
    private const float MostNeckTurn = 110f;
    // A player's own arm and shoulders at the size of a scout, which other players' games can't measure.
    private const float PlayerArm = 0.575f;
    private const float PlayerShoulder = 0.158f;

    private static readonly Dictionary<Character, ScoutArms> All = new();

    private readonly Character character;
    private readonly HandPose[] latest = new HandPose[2];
    private readonly HandPose[] shown = new HandPose[2];
    private readonly float[] weights = new float[2];
    private readonly bool[] posed = new bool[2];
    private readonly ArmSolver[] solvers = { new(), new() };
    private float lastUpdate;
    private float headWeight;
    private Quaternion shownHead = Quaternion.identity;
    private HeldPack pack;
    private bool drivingItem;

    public int ItemHand { get; set; } = 1;
    public bool HasItemPose { get; set; }
    public Quaternion ItemRotation { get; set; }
    /// <summary>The part of the item that's in the palm, measured from the item without its rotation.</summary>
    public Vector3 ItemPoint { get; set; }
    /// <summary>Which hand has the backpack in it, or -1.</summary>
    public int PackHand { get; set; } = -1;

    public bool HasHead { get; set; }
    /// <summary>Where the player's face points, in the world.</summary>
    public Quaternion HeadRotation { get; set; } = Quaternion.identity;

    private bool Fresh => Time.unscaledTime - lastUpdate < Timeout;

    private ScoutArms(Character character) => this.character = character;

    public static ScoutArms For(Character character)
    {
        if (!All.TryGetValue(character, out ScoutArms arms))
            All[character] = arms = new ScoutArms(character);
        return arms;
    }

    public static bool TryGet(Character character, out ScoutArms arms) => All.TryGetValue(character, out arms);

    /// <summary>True when this is someone else's scout and their real hand decides where their item is.</summary>
    public static bool HoldsItemFor(Character character) =>
        character && !character.IsLocal && All.TryGetValue(character, out ScoutArms arms) && arms.Fresh && arms.latest[arms.ItemHand].Active;

    /// <summary>True for anyone whose real head or hands are moving their scout, this player included.</summary>
    public static bool IsInVR(Character character) =>
        character && All.TryGetValue(character, out ScoutArms arms) && arms.Fresh && (arms.HasHead || arms.latest[0].Active || arms.latest[1].Active);

    public HandPose Get(int hand) => latest[hand];

    public void Set(int hand, HandPose pose)
    {
        latest[hand] = pose;
        lastUpdate = Time.unscaledTime;
    }

    public static void TickAll(float dt)
    {
        foreach (Character gone in All.Keys.Where(c => !c).ToList())
            All.Remove(gone);
        foreach (ScoutArms arms in All.Values)
            arms.Tick(dt);
    }

    private void Tick(float dt)
    {
        ScoutRig rig = ScoutRig.For(character);
        bool able = Fresh && rig != null && !character.data.dead && !character.data.fullyPassedOut;
        bool facing = able && HasHead;
        if (facing)
            shownHead = character.IsLocal || headWeight <= 0f ? HeadRotation : Quaternion.Slerp(shownHead, HeadRotation, Utils.Smooth(20f, dt));
        headWeight = Mathf.MoveTowards(headWeight, facing ? 1f : 0f, dt * FadeSpeed);

        for (int hand = 0; hand < 2; hand++)
        {
            bool active = able && latest[hand].Active;
            weights[hand] = Mathf.MoveTowards(weights[hand], active ? 1f : 0f, dt * FadeSpeed);
            if (!active)
            {
                if (posed[hand])
                    rig?.Arms[hand].Fingers.Relax();
                posed[hand] = false;
                continue;
            }

            // Smoothing covers the gaps between network updates. Our own hands are already up to date.
            Vector3 wrist = latest[hand].Anchored ? latest[hand].Wrist - Shoulders(rig, true) : latest[hand].Wrist;
            float blend = character.IsLocal || weights[hand] < 0.05f ? 1f : Utils.Smooth(20f, dt);
            shown[hand].Wrist = Vector3.Lerp(shown[hand].Wrist, wrist, blend);
            shown[hand].Rotation = Quaternion.Slerp(Usable(shown[hand].Rotation), latest[hand].Rotation, blend);
            shown[hand].Grip = Mathf.Lerp(shown[hand].Grip, latest[hand].Grip, blend);
            shown[hand].Index = Mathf.Lerp(shown[hand].Index, latest[hand].Index, blend);

            // The arm is physical, so the fingers follow wherever the hand really ended up.
            ScoutRig.Arm arm = rig.Arms[hand];
            arm.Fingers.Pose(arm.HandPart.transform.rotation * Quaternion.Inverse(arm.HandPartFix), shown[hand].Grip, shown[hand].Index);
            posed[hand] = true;
        }

        if (character.IsLocal || rig == null)
            return;
        PlaceItem(rig);
        PlacePack(rig, able, dt);
    }

    private static Quaternion Usable(Quaternion q) => q == default ? Quaternion.identity : q;

    private static Vector3 Shoulders(ScoutRig rig, bool physics)
    {
        Bodypart left = rig.Arms[0].ShoulderPart, right = rig.Arms[1].ShoulderPart;
        return physics ? (left.Rig.position + right.Rig.position) * 0.5f : (left.transform.position + right.transform.position) * 0.5f;
    }

    /// <summary>Runs while the scout is in its animated pose, right before PEAK copies that onto the ragdoll.</summary>
    public void ApplyPose()
    {
        ScoutRig rig = ScoutRig.For(character);
        if (rig == null)
            return;
        Vector3 leftShoulder = rig.Arms[0].ShoulderPart.transform.position, rightShoulder = rig.Arms[1].ShoulderPart.transform.position;
        Vector3 across = (rightShoulder - leftShoulder).Flat().normalized;
        Vector3 forward = Vector3.Cross(across, Vector3.up);
        for (int hand = 0; hand < 2; hand++)
        {
            if (weights[hand] > 0f && forward.sqrMagnitude > 0.5f)
                PoseArm(rig.Arms[hand], hand, (leftShoulder + rightShoulder) * 0.5f, across, Quaternion.LookRotation(forward, Vector3.up));
            else
                solvers[hand].Restart();
        }

        // PEAK copies this pose onto the ragdoll right after this, so the neck is still a physical one.
        if (headWeight <= 0f)
            return;
        Transform head = character.GetBodypart(BodypartType.Head).transform;
        Quaternion animated = head.rotation;
        head.rotation = Quaternion.Slerp(animated, Quaternion.RotateTowards(animated, shownHead, MostNeckTurn), headWeight);
    }

    private void PoseArm(ScoutRig.Arm arm, int hand, Vector3 shoulders, Vector3 across, Quaternion body)
    {
        Transform upper = arm.ShoulderPart.transform, lower = arm.ElbowPart.transform, end = arm.HandPart.transform;
        Vector3 shoulder = upper.position;
        Vector3 wrist = shoulders + shown[hand].Wrist;
        if (!latest[hand].Anchored)
        {
            // Scouts' arms are shorter than people's. Bending as much as the player's matters more than reaching as far,
            // or they'd be stuck out straight most of the time.
            Vector3 reach = shown[hand].Wrist - across * (hand == 0 ? -PlayerShoulder : PlayerShoulder);
            wrist = shoulder + reach * Mathf.Min((arm.UpperLength + arm.LowerLength) / PlayerArm, 1f);
        }

        Quaternion rotation = Usable(shown[hand].Rotation);
        ArmSolver solver = solvers[hand];
        solver.Solve(shoulder, wrist, rotation, arm.UpperLength, arm.LowerLength, body, hand == 0, arm.PalmAtRest, Time.fixedDeltaTime);
        float weight = weights[hand];
        Quaternion wantedLower = Quaternion.Slerp(lower.rotation, solver.Lower * arm.LowerPartFix, weight);
        Quaternion wantedHand = Quaternion.Slerp(end.rotation, rotation * arm.HandPartFix, weight);
        // From the shoulder down, because turning one part swings the ones after it along.
        upper.rotation = Quaternion.Slerp(upper.rotation, solver.Upper * arm.UpperPartFix, weight);
        lower.rotation = wantedLower;
        end.rotation = wantedHand;
    }

    private Vector3 Palm(ScoutRig rig, int hand)
    {
        ScoutRig.Arm arm = rig.Arms[hand];
        Transform part = arm.HandPart.transform;
        return part.position + part.rotation * arm.FingersLocal * PalmOffset;
    }

    private void PlaceItem(ScoutRig rig)
    {
        Item item = character.data.currentItem;
        bool drive = HoldsItemFor(character);
        if (drive != drivingItem)
        {
            drivingItem = drive;
            // PEAK bolts both hands to the item, which would fight the real hand.
            if (drive)
                Detach(item);
            else if (item)
                character.refs.items.AttachItem(item);
        }
        if (!drive || !item || !HasItemPose)
            return;

        VRItems.Carry(item);
        Vector3 position = Palm(rig, ItemHand) - ItemRotation * ItemPoint;
        item.transform.SetPositionAndRotation(position, ItemRotation);
        if (item.rig.isKinematic)
            return;
        item.rig.linearVelocity = Vector3.zero;
        item.rig.angularVelocity = Vector3.zero;
    }

    /// <summary>PEAK's own version leaves the right hand bolted on when an item only needs one hand.</summary>
    private void Detach(Item item)
    {
        if (!item)
            return;
        foreach (BodypartType type in new[] { BodypartType.Hand_L, BodypartType.Hand_R })
        {
            foreach (FixedJoint joint in character.GetBodypartRig(type).GetComponents<FixedJoint>())
            {
                if (joint.connectedBody == item.rig)
                    Object.Destroy(joint);
            }
        }
    }

    private void PlacePack(ScoutRig rig, bool able, float dt)
    {
        bool show = able && PackHand >= 0 && latest[PackHand].Active && HeldPack.IsWorn(character);
        if (pack != null && (!show || !pack.Fits(character)))
        {
            pack.PutBack();
            pack = null;
        }
        if (!show)
            return;
        pack ??= new HeldPack(character);
        pack.Place(Palm(rig, PackHand), Usable(shown[PackHand].Rotation), dt);
    }
}
