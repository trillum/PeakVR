using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PeakVR.Game;

/// <summary>
/// How a scout's arms are built: which bones carry them, how long they are, and which way each bone points.
/// Worked out from the pose the model was made in, where the arms are held out sideways with the palms down.
/// </summary>
public sealed class ScoutRig
{
    public sealed class Arm
    {
        public Bodypart ShoulderPart, ElbowPart, HandPart;
        /// <summary>The skinned bones. Usually the same objects as the body parts.</summary>
        public Transform UpperBone, LowerBone, HandBone;
        public float UpperLength, LowerLength;
        /// <summary>Turns "forward along the arm, up towards the elbow's point" into each bone's own rotation.</summary>
        public Quaternion UpperFix, LowerFix;
        /// <summary>Turns "forward along the fingers, up out of the palm" into the hand's own rotation.</summary>
        public Quaternion HandFix, HandPartFix;
        /// <summary>The same as <see cref="UpperFix"/> and <see cref="LowerFix"/>, for the physical body parts.</summary>
        public Quaternion UpperPartFix, LowerPartFix;
        /// <summary>Which way the palm faces when nothing is twisted, with the forearm forward and the elbow pointing up.</summary>
        public Vector3 PalmAtRest;
        public Vector3 FingersLocal;
        public Fingers Fingers;

        public bool HasArm => UpperBone && LowerBone;
    }

    private const float RetryDelay = 5f;

    private static readonly Dictionary<Character, ScoutRig> Rigs = new();
    private static float retryAt;

    public readonly SkinnedMeshRenderer Source;
    public readonly Arm[] Arms = new Arm[2];

    private readonly Transform[] bones;
    private readonly Matrix4x4[] bind;

    /// <summary>Null while the scout is still being put together.</summary>
    public static ScoutRig For(Character character)
    {
        if (!character)
            return null;
        if (Rigs.TryGetValue(character, out ScoutRig rig) && rig.Source)
            return rig;

        foreach (Character gone in Rigs.Keys.Where(c => !c).ToList())
            Rigs.Remove(gone);
        if (!character._refsInitialized || character.refs == null || !character.refs.mainRenderer || Time.unscaledTime < retryAt)
            return null;

        try
        {
            rig = new ScoutRig(character);
        }
        catch (Exception e)
        {
            retryAt = Time.unscaledTime + RetryDelay;
            Plugin.Log.LogError($"Couldn't work out {character.name}'s arms: {e}");
            return null;
        }
        Rigs[character] = rig;
        return rig;
    }

    private ScoutRig(Character character)
    {
        Source = character.refs.mainRenderer;
        bones = Source.bones;
        bind = Source.sharedMesh.bindposes;

        Transform head = character.GetBodypart(BodypartType.Head).transform;
        Transform hip = character.GetBodypart(BodypartType.Hip).transform;
        Transform left = character.GetBodypart(BodypartType.Arm_L).transform;
        Transform right = character.GetBodypart(BodypartType.Arm_R).transform;
        Vector3 up = (ModelPosition(head) - ModelPosition(hip)).normalized;
        Vector3 across = Vector3.ProjectOnPlane(ModelPosition(right) - ModelPosition(left), up).normalized;
        Vector3 back = -Vector3.Cross(across, up);

        Arms[0] = BuildArm(character, BodypartType.Arm_L, BodypartType.Elbow_L, BodypartType.Hand_L, up, back);
        Arms[1] = BuildArm(character, BodypartType.Arm_R, BodypartType.Elbow_R, BodypartType.Hand_R, up, back);
    }

    private Arm BuildArm(Character character, BodypartType shoulderType, BodypartType elbowType, BodypartType handType, Vector3 up, Vector3 back)
    {
        var arm = new Arm
        {
            ShoulderPart = character.GetBodypart(shoulderType),
            ElbowPart = character.GetBodypart(elbowType),
            HandPart = character.GetBodypart(handType)
        };
        Transform shoulder = arm.ShoulderPart.transform, elbow = arm.ElbowPart.transform, hand = arm.HandPart.transform;
        arm.HandBone = FindBone(hand);
        arm.LowerBone = FindBone(elbow);
        arm.UpperBone = FindBone(shoulder);
        if (arm.LowerBone == arm.HandBone || arm.UpperBone == arm.LowerBone)
            arm.UpperBone = arm.LowerBone = null;
        arm.UpperLength = Vector3.Distance(shoulder.position, elbow.position);
        arm.LowerLength = Vector3.Distance(elbow.position, hand.position);

        Vector3 upper = (ModelPosition(elbow) - ModelPosition(shoulder)).normalized;
        Vector3 lower = (ModelPosition(hand) - ModelPosition(elbow)).normalized;
        if (arm.HasArm)
        {
            arm.UpperFix = Fix(arm.UpperBone, upper, back);
            arm.LowerFix = Fix(arm.LowerBone, lower, back);
        }
        arm.UpperPartFix = Fix(shoulder, upper, back);
        arm.LowerPartFix = Fix(elbow, lower, back);
        arm.PalmAtRest = Quaternion.Inverse(Quaternion.LookRotation(lower, back)) * -up;
        arm.HandPartFix = Fix(hand, lower, -up);
        arm.HandFix = arm.HandBone ? Fix(arm.HandBone, lower, -up) : arm.HandPartFix;
        arm.FingersLocal = Quaternion.Inverse(ModelRotation(hand)) * lower;
        IEnumerable<Transform> handBones = bones.Where(b => b && b != hand && b.IsChildOf(hand) && IndexOf(b.parent) >= 0).Distinct().OrderBy(Depth);
        arm.Fingers = Fingers.Find(handBones, b => Quaternion.Inverse(ModelRotation(b.parent)) * ModelRotation(b), handType == BodypartType.Hand_L);

        Plugin.Log.LogDebug($"{character.name} {handType}: bones {Name(arm.UpperBone)}, {Name(arm.LowerBone)}, {Name(arm.HandBone)}; " +
                            $"lengths {arm.UpperLength:0.00} + {arm.LowerLength:0.00}; from the model: {IndexOf(hand) >= 0}");
        return arm;
    }

    private static string Name(Transform bone) => bone ? bone.name : "none";

    private Quaternion Fix(Transform bone, Vector3 forward, Vector3 up) =>
        Quaternion.Inverse(Quaternion.LookRotation(forward, up)) * ModelRotation(bone);

    /// <summary>The physics part isn't always itself a bone, so take whichever bone carries it.</summary>
    private Transform FindBone(Transform part) =>
        bones.FirstOrDefault(b => b == part)
        ?? bones.Where(b => b && b.IsChildOf(part)).OrderBy(Depth).FirstOrDefault()
        ?? bones.Where(b => b && part.IsChildOf(b)).OrderByDescending(Depth).FirstOrDefault();

    private static int Depth(Transform t)
    {
        int depth = 0;
        for (; t; t = t.parent)
            depth++;
        return depth;
    }

    private int IndexOf(Transform bone)
    {
        int index = Array.IndexOf(bones, bone);
        return index < bind.Length ? index : -1;
    }

    private Vector3 ModelPosition(Transform part)
    {
        int index = IndexOf(part);
        if (index >= 0)
            return bind[index].inverse.GetColumn(3);
        Transform bone = FindBone(part);
        int nearest = IndexOf(bone);
        return nearest >= 0
            ? bind[nearest].inverse.MultiplyPoint3x4(bone.InverseTransformPoint(part.position))
            : Source.transform.InverseTransformPoint(part.position);
    }

    private Quaternion ModelRotation(Transform part)
    {
        int index = IndexOf(part);
        if (index >= 0)
            return bind[index].inverse.rotation;
        Transform bone = FindBone(part);
        int nearest = IndexOf(bone);
        return nearest >= 0
            ? bind[nearest].inverse.rotation * (Quaternion.Inverse(bone.rotation) * part.rotation)
            : Quaternion.Inverse(Source.transform.rotation) * part.rotation;
    }
}
