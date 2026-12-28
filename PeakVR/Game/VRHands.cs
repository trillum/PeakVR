using System.Collections.Generic;
using System.Linq;
using PeakVR.XR;
using UnityEngine;

namespace PeakVR.Game;

/// <summary>
/// The arms the player sees. Each is a second copy of the scout's own model with every bone except that arm shrunk to
/// nothing, so skin colour and customisation always match. The hand is exactly where the real one is unless something
/// solid is in the way, and the elbow is worked out from there. Unlike the scout's own arms, these don't lag behind.
/// </summary>
public static class VRHands
{
    /// <summary>From the wrist to the middle of the palm, in metres.</summary>
    public const float PalmOffset = 0.07f;
    private const float RefreshInterval = 1f;
    private const float CurlSpeed = 12f;
    /// <summary>Fingers hooked over rock, rather than balled up inside it.</summary>
    private const float HoldCurl = 0.4f;
    /// <summary>
    /// Scouts' arms are as thick as they are long, so up close they fill the view and fold into lumps. Drawn slimmer,
    /// they bend like arms. Length is along Y.
    /// </summary>
    private static readonly Vector3 UpperArm = new(0.48f, 1f, 0.48f);
    private static readonly Vector3 LowerArm = new(0.6f, 1f, 0.6f);
    private const float HandSize = 0.78f;
    /// <summary>How much of an arm is above the elbow. A scout's own forearm is half as long as its upper arm.</summary>
    private const float UpperShare = 0.53f;
    /// <summary>
    /// A handle doesn't sit square in a closed fist, it leans forward. Knuckles are this much of the way from square to it
    /// towards where the controller points, which is also about where the forearm is.
    /// </summary>
    private const float KnuckleShare = 0.85f;
    private const float MostKnuckleTilt = 35f;
    // The ball that bumps into things, between the palm and the knuckles.
    private const float HandRadius = 0.05f;
    private const float KnuckleReach = 0.03f;
    /// <summary>How far a hand rubs along something between ticks, in metres.</summary>
    private const float RubStep = 0.04f;

    private sealed class Arm
    {
        public GameObject Root;
        public Transform Upper, Lower, Wrist, Hidden;
        public readonly List<(Renderer Source, Renderer Copy)> Skins = new();
        public ScoutRig.Arm Rig;
        public Fingers Fingers;
        public float Grip, Index;
        public readonly ArmSolver Solver = new();
        public readonly SolidHand Solid = new();
        public int SolidFrame;
        public float Rubbed;
        public Vector3 UpperScale, LowerScale;
        public float GripBlend;
        public Vector3 WristPosition;
        public Vector3 Elbow;
        /// <summary>Out of the back of the wrist.</summary>
        public Vector3 Back;
        public Quaternion Rotation = Quaternion.identity;
    }

    private static readonly Arm[] Arms = new Arm[2];

    private static Character owner;
    private static ScoutRig rig;
    private static int version;
    private static float nextRefresh;

    public static void Update(Character character)
    {
        bool show = VRRig.InBody && character != null;
        VRAvatar.Update(character, show);
        if (show && (character != owner || version != VRAvatar.Version || rig == null || !rig.Source || Arms[0]?.Root == null || Arms[1]?.Root == null))
            Build(character);
        else if (show && Time.unscaledTime > nextRefresh)
            Refresh();

        for (int i = 0; i < 2; i++)
        {
            Arm arm = Arms[i];
            if (arm?.Root == null)
                continue;
            bool visible = show && VRInput.Get(i).Tracked;
            if (arm.Root.activeSelf != visible)
                arm.Root.SetActive(visible);
            if (visible)
                Curl(arm, i, character);
            else
                arm.Solid.Restart();
        }
        Place();
        Share(character, show);
    }

    /// <summary>Fingers follow the buttons, but close around whatever the hand is holding.</summary>
    private static void Curl(Arm arm, int index, Character character)
    {
        VRController controller = VRInput.Get(index);
        float least = VRBackpack.Hand == index ? 1f
            : VRClimber.IsHolding(index) ? HoldCurl
            : VRItems.IsIn(index) ? VRItems.Curl
            : 0f;
        float most = VRClimber.IsHolding(index) ? HoldCurl : 1f;
        float step = Time.unscaledDeltaTime * CurlSpeed;
        arm.Grip = Mathf.MoveTowards(arm.Grip, Mathf.Clamp(controller.GripAmount, least, most), step);
        arm.Index = Mathf.MoveTowards(arm.Index, Mathf.Clamp(controller.TriggerAmount, least, most), step);
    }

    /// <summary>Hands the same pose to the scout's physical body, which is what the shadow and other players show.</summary>
    private static void Share(Character character, bool show)
    {
        if (!character)
            return;
        ScoutArms scout = ScoutArms.For(character);
        for (int i = 0; i < 2; i++)
        {
            Arm arm = Arms[i];
            var pose = new HandPose { Rotation = Quaternion.identity };
            if (show && arm?.Root != null && arm.Root.activeSelf)
            {
                pose.Active = true;
                pose.Anchored = VRClimber.IsHolding(i);
                pose.Wrist = pose.Anchored ? arm.WristPosition : arm.WristPosition - VRBody.ShoulderCenter;
                pose.Rotation = arm.Rotation;
                pose.Grip = arm.Grip;
                pose.Index = arm.Index;
            }
            scout.Set(i, pose);
        }
        scout.ItemHand = VRItems.Hand;
        scout.HasItemPose = show && character.data.currentItem;
        if (scout.HasItemPose)
        {
            VRItems.TryGetHeldPose(character.data.currentItem, out _, out Quaternion itemRotation);
            scout.ItemRotation = itemRotation;
            scout.ItemPoint = VRItems.HeldPoint(character.data.currentItem);
        }
        scout.PackHand = VRBackpack.Hand;
        scout.HasHead = show && VRInput.HeadTracked;
        scout.HeadRotation = VRRig.HeadRotation;
    }

    public static void Place()
    {
        for (int i = 0; i < 2; i++)
        {
            Arm arm = Arms[i];
            if (arm?.Root != null && arm.Root.activeSelf)
                Place(arm, i);
        }
    }

    /// <summary>The middle of the palm the player sees: the real one's, unless something solid is in the way.</summary>
    public static Vector3 Palm(int hand)
    {
        Arm arm = Arms[hand];
        bool stopped = arm?.Root != null && arm.Root.activeSelf && VRSettings.SolidHands.On;
        return VRRig.HandPosition(hand) + (stopped ? arm.Solid.Pushed : Vector3.zero);
    }

    /// <summary>Where a hand is drawn. Forward is along the fingers and up is out of the palm.</summary>
    public static bool TryGetWrist(int hand, out Vector3 position, out Quaternion rotation)
    {
        Arm arm = Arms[hand];
        position = arm?.WristPosition ?? default;
        rotation = arm?.Rotation ?? Quaternion.identity;
        return arm?.Root != null && arm.Root.activeSelf;
    }

    /// <param name="back">Out of the back of the wrist, square to the forearm.</param>
    public static bool TryGetForearm(int hand, out Vector3 elbow, out Vector3 wrist, out Vector3 back)
    {
        elbow = Arms[hand]?.Elbow ?? default;
        back = Arms[hand]?.Back ?? default;
        return TryGetWrist(hand, out wrist, out _);
    }

    private static void Build(Character character)
    {
        foreach (Arm arm in Arms)
        {
            if (arm?.Root != null)
                Object.Destroy(arm.Root);
        }

        owner = character;
        version = VRAvatar.Version;
        rig = ScoutRig.For(character);
        for (int i = 0; i < 2; i++)
            Arms[i] = rig == null ? null : BuildArm(rig, i);
        Refresh();
    }

    private static Arm BuildArm(ScoutRig scout, int index)
    {
        ScoutRig.Arm source = scout.Arms[index];
        if (!source.HandBone)
        {
            Plugin.Log.LogWarning($"No {source.HandPart.partType} bone on the scout, so that arm won't be drawn.");
            return null;
        }

        var arm = new Arm { Rig = source, Root = new GameObject($"PeakVR {source.HandPart.partType}") };
        arm.Wrist = CreateBone("Wrist", arm.Root.transform, source.HandBone.lossyScale * HandSize);
        arm.Hidden = CreateBone("Hidden", arm.Root.transform, Vector3.zero);
        var copies = new Dictionary<Transform, Transform> { [source.HandBone] = arm.Wrist };
        if (source.HasArm)
        {
            arm.Upper = copies[source.UpperBone] = CreateBone("Upper", arm.Root.transform, Vector3.Scale(source.UpperBone.lossyScale, UpperArm));
            arm.Lower = copies[source.LowerBone] = CreateBone("Lower", arm.Root.transform, Vector3.Scale(source.LowerBone.lossyScale, LowerArm));
            arm.UpperScale = arm.Upper.localScale;
            arm.LowerScale = arm.Lower.localScale;
        }

        Transform first = source.HasArm ? source.UpperBone : source.HandBone;
        foreach (SkinnedMeshRenderer skin in VRAvatar.Skins)
        {
            if (!skin.bones.Any(b => b && b.IsChildOf(first)))
                continue;
            SkinnedMeshRenderer copy = VRAvatar.CopySkin(skin, arm.Root.transform, b => b && b.IsChildOf(first) ? Copy(b, copies) : arm.Hidden);
            copy.forceRenderingOff = !VRAvatar.FromInside;
            arm.Skins.Add((skin, copy));
        }
        arm.Fingers = source.Fingers.On(copies);
        Object.DontDestroyOnLoad(arm.Root);
        return arm;
    }

    private static Transform CreateBone(string name, Transform parent, Vector3 scale)
    {
        Transform bone = new GameObject(name).transform;
        bone.SetParent(parent, false);
        bone.localScale = scale;
        return bone;
    }

    private static Transform Copy(Transform bone, Dictionary<Transform, Transform> copies)
    {
        if (copies.TryGetValue(bone, out Transform copy))
            return copy;
        copy = CreateBone(bone.name, Copy(bone.parent, copies), bone.localScale);
        copy.SetLocalPositionAndRotation(bone.localPosition, bone.localRotation);
        copies[bone] = copy;
        return copy;
    }

    /// <summary>Where the player's own fingers point, and which way their palm faces.</summary>
    public static void GetAxes(int index, out Vector3 fingers, out Vector3 palm)
    {
        // OpenXR's grip pose: the palm faces sideways, and Y is square to the handle.
        VRController controller = VRInput.Get(index);
        Quaternion grip = VRRig.ToWorld(controller.Rotation);
        fingers = grip * Vector3.down;
        palm = grip * (index == 0 ? Vector3.right : Vector3.left);
        Vector3 pointing = Vector3.ProjectOnPlane(VRRig.ToWorld(controller.AimRotation) * Vector3.forward, palm);
        float tilt = Vector3.SignedAngle(fingers, pointing, palm);
        // The handle leans towards the thumb. Anything else isn't a pointing direction this makes sense for.
        bool towardsThumb = Vector3.Dot(pointing, grip * Vector3.forward) > 0f;
        if (towardsThumb && Mathf.Abs(tilt) < 90f)
            fingers = Quaternion.AngleAxis(Mathf.Clamp(tilt * KnuckleShare, -MostKnuckleTilt, MostKnuckleTilt), palm) * fingers;
    }

    private static void Place(Arm arm, int index)
    {
        GetAxes(index, out Vector3 fingers, out Vector3 palm);
        bool holding = VRClimber.TryGetHoldPoint(index, out Vector3 point, out Vector3 normal);
        if (holding)
            arm.Solid.Put(point + normal * (HandRadius * VRRig.Scale));
        else if (VRSettings.SolidHands.On)
            StopAtWalls(arm, index, fingers);
        Vector3 position = holding ? VRRig.HandPosition(index) : Palm(index);

        arm.GripBlend = Mathf.MoveTowards(arm.GripBlend, holding ? 1f : 0f, Time.deltaTime * 12f);
        if (holding)
        {
            // Lay the hand flat on whatever it's holding.
            Vector3 along = Vector3.ProjectOnPlane(fingers, normal);
            if (along.sqrMagnitude < 0.05f)
                along = Vector3.ProjectOnPlane(Vector3.up, normal);
            fingers = Vector3.Slerp(fingers, along.normalized, arm.GripBlend).normalized;
            palm = Vector3.Slerp(palm, -normal, arm.GripBlend);
            position = Vector3.Lerp(position, point + normal * (0.02f * VRRig.Scale), arm.GripBlend);
        }

        arm.Rotation = Quaternion.LookRotation(fingers, palm);
        arm.WristPosition = position - fingers * (PalmOffset * VRRig.Scale);
        arm.Wrist.SetPositionAndRotation(arm.WristPosition, arm.Rotation * arm.Rig.HandFix);
        arm.Fingers.Pose(arm.Rotation, arm.Grip, arm.Index);
        if (arm.Rig.HasArm)
            PlaceArm(arm, index);
        else
        {
            arm.Elbow = arm.WristPosition - fingers * VRRig.Scale * 0.25f;
            arm.Back = arm.Rotation * Vector3.down;
            arm.Hidden.position = arm.WristPosition;
        }
    }

    private static void StopAtWalls(Arm arm, int index, Vector3 fingers)
    {
        // This runs again right before drawing, with a newer pose but no more time gone by.
        float dt = arm.SolidFrame == Time.frameCount ? 0f : Time.deltaTime;
        arm.SolidFrame = Time.frameCount;

        SolidHand solid = arm.Solid;
        bool touching = solid.Touching;
        Vector3 before = solid.Position;
        float scale = VRRig.Scale;
        solid.Move(VRRig.HandPosition(index) + fingers * (KnuckleReach * scale), VRRig.Head, HandRadius * scale, SolidWorld.Instance, dt);
        if (dt <= 0f || !solid.Touching)
            return;

        VRController controller = VRInput.Get(index);
        if (!touching)
        {
            arm.Rubbed = 0f;
            Haptics.Pulse(controller, Mathf.Clamp(controller.Velocity.magnitude * 0.25f, 0.15f, 0.7f), 0.02f);
            return;
        }
        arm.Rubbed += (solid.Position - before).magnitude / scale;
        if (arm.Rubbed < RubStep)
            return;
        arm.Rubbed = 0f;
        Haptics.Pulse(controller, 0.08f, 0.01f);
    }

    private static void PlaceArm(Arm arm, int index)
    {
        // The elbow comes from the player's own shoulder. The scout's is lower and further back, out of the way of their view.
        float length = VRBody.ArmLength;
        ArmSolver solver = arm.Solver;
        solver.Solve(VRBody.Shoulder(index), arm.WristPosition, arm.Rotation, length * UpperShare, length * (1f - UpperShare), VRBody.Rotation, index == 0,
            arm.Rig.PalmAtRest, Time.unscaledDeltaTime);
        if (!VRAvatar.TryGetShoulder(index, out Vector3 shoulder))
            shoulder = VRBody.Shoulder(index);
        Quaternion toShoulder = Quaternion.FromToRotation(solver.Elbow - VRBody.Shoulder(index), solver.Elbow - shoulder);

        arm.Elbow = solver.Elbow;
        arm.Back = -solver.Palm;
        arm.Upper.SetPositionAndRotation(shoulder, toShoulder * solver.Upper * arm.Rig.UpperFix);
        arm.Lower.SetPositionAndRotation(arm.Elbow, solver.Lower * arm.Rig.LowerFix);
        // Lengthening the whole sleeve evenly, instead of leaving a gap at the joint for the skin to be dragged across.
        arm.Upper.localScale = Lengthen(arm.UpperScale, arm.Rig.UpperFix, Vector3.Distance(shoulder, arm.Elbow) / arm.Rig.UpperLength);
        arm.Lower.localScale = Lengthen(arm.LowerScale, arm.Rig.LowerFix, Vector3.Distance(arm.Elbow, arm.WristPosition) / arm.Rig.LowerLength);

        // The rest of the body collapses into the shoulder, which closes the end of the sleeve.
        arm.Hidden.position = shoulder;
    }

    /// <summary>Stretches a bone along its own length only. One that isn't lined up with any of its axes stays as it is.</summary>
    private static Vector3 Lengthen(Vector3 scale, Quaternion fix, float by)
    {
        Vector3 along = Quaternion.Inverse(fix) * Vector3.forward;
        for (int i = 0; i < 3; i++)
        {
            if (Mathf.Abs(along[i]) > 0.95f)
                scale[i] *= by;
        }
        return scale;
    }

    /// <summary>Only the player sees these. In a mirror, the scout's own arms copy them.</summary>
    public static void SetVisible(bool visible)
    {
        foreach (Arm arm in Arms)
        {
            if (arm == null)
                continue;
            foreach ((_, Renderer copy) in arm.Skins)
            {
                if (copy)
                    copy.forceRenderingOff = !visible;
            }
        }
    }

    /// <summary>Keeps the arms' look up to date.</summary>
    private static void Refresh()
    {
        nextRefresh = Time.unscaledTime + RefreshInterval;
        foreach (Arm arm in Arms)
        {
            if (arm?.Root == null)
                continue;
            foreach ((Renderer source, Renderer copy) in arm.Skins)
                VRAvatar.CopyLook(source, copy);
        }
    }
}
