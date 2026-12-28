using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PeakVR.Game;

/// <summary>Curls the fingers of one hand, on the scout's own model or on a copy of it.</summary>
public sealed class Fingers
{
    private enum Kind { Palm, Index, Others, Thumb }

    private struct Joint
    {
        public Transform Bone;
        public Quaternion Rest;
        public Kind Kind;
        /// <summary>0 at the knuckle.</summary>
        public int Segment;
    }

    /// <summary>Nobody holds their fingers perfectly straight.</summary>
    private const float Relaxed = 0.12f;
    private static readonly float[] FingerBend = { 75f, 90f, 55f };
    /// <summary>The base tips in over the palm, then the rest folds across the fingers.</summary>
    private static readonly float[] ThumbBend = { 15f, 70f, 35f };

    // Parents come before children.
    private readonly Joint[] joints;
    private readonly bool left;

    private Fingers(Joint[] joints, bool left)
    {
        this.joints = joints;
        this.left = left;
    }

    /// <param name="rest">Each bone's rotation inside its parent when the hand is flat.</param>
    public static Fingers Find(IEnumerable<Transform> handBones, Func<Transform, Quaternion> rest, bool left)
    {
        var joints = new List<Joint>();
        foreach (Transform bone in handBones)
        {
            Kind kind = KindOf(bone.name);
            int parent = joints.FindIndex(j => j.Bone == bone.parent);
            int segment = parent >= 0 && joints[parent].Kind == kind ? joints[parent].Segment + 1 : 0;
            joints.Add(new Joint { Bone = bone, Rest = rest(bone), Kind = kind, Segment = segment });
        }
        return new Fingers(joints.ToArray(), left);
    }

    private static Kind KindOf(string name) =>
        name.StartsWith("Index") ? Kind.Index
        : name.StartsWith("Thumb") ? Kind.Thumb
        : name.StartsWith("Middle") || name.StartsWith("Ring") || name.StartsWith("Pinky") ? Kind.Others
        : Kind.Palm;

    /// <summary>The same fingers on a copy of the hand.</summary>
    public Fingers On(IReadOnlyDictionary<Transform, Transform> copies) =>
        new(joints.Where(j => copies.ContainsKey(j.Bone)).Select(j =>
        {
            j.Bone = copies[j.Bone];
            return j;
        }).ToArray(), left);

    /// <param name="hand">Forward along the fingers, up out of the palm.</param>
    /// <param name="grip">0 is open and 1 is a fist.</param>
    /// <param name="index">The same for the index finger alone.</param>
    public void Pose(Quaternion hand, float grip, float index)
    {
        Vector3 fingerAxis = hand * Vector3.left;
        Vector3 thumbSide = hand * (left ? Vector3.left : Vector3.right);
        Vector3 thumbIn = Vector3.Cross(thumbSide, hand * Vector3.up);
        Vector3 thumbAcross = Vector3.Cross(hand * Vector3.forward, -thumbSide);
        foreach (Joint joint in joints)
        {
            if (!joint.Bone)
                continue;
            joint.Bone.localRotation = joint.Rest;
            if (joint.Kind == Kind.Palm)
                continue;
            bool thumb = joint.Kind == Kind.Thumb;
            float[] bend = thumb ? ThumbBend : FingerBend;
            float curl = Mathf.Lerp(Relaxed, 1f, joint.Kind == Kind.Index ? index : grip);
            joint.Bone.rotation = Quaternion.AngleAxis(bend[Mathf.Min(joint.Segment, bend.Length - 1)] * curl, !thumb ? fingerAxis : joint.Segment == 0 ? thumbIn : thumbAcross) * joint.Bone.rotation;
        }
    }

    public void Relax()
    {
        foreach (Joint joint in joints)
        {
            if (joint.Bone)
                joint.Bone.localRotation = joint.Rest;
        }
    }
}
