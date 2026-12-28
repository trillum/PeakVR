using System;
using System.Collections.Generic;
using System.Linq;
using PeakVR.Game;
using UnityEngine;

namespace PeakVR.Tests;

/// <summary>Compares the arms the mod works out from a controller with where real arms go in 45 everyday poses.</summary>
public static class ArmTests
{
    // A grown-up's arm in metres, and how much of the drawn one is above the elbow.
    private const float UpperArm = 0.307f, Forearm = 0.27f, ArmLength = 0.575f, UpperShare = 0.53f;
    private const float Frame = 1f / 72f;

    private static readonly Vector3 Shoulder = new(0.17f, 0f, 0f);
    /// <summary>Which way a scout's palm faces along its forearm before anything twists it.</summary>
    private static readonly Vector3 PalmAtRest = Vector3.right;

    private sealed class Pose
    {
        public string Name;
        public Vector3 Elbow, Wrist, Fingers, Palm;
        public Quaternion Hand => Quaternion.LookRotation(Fingers, Palm);
    }

    /// <param name="upper">Which way the upper arm points.</param>
    /// <param name="forearm">Which way the forearm points.</param>
    /// <param name="palm">Roughly which way the palm faces.</param>
    /// <param name="flex">How far the hand is bent towards the palm, in degrees.</param>
    /// <param name="tilt">How far it's tilted towards the little finger.</param>
    private static Pose P(string name, Vector3 upper, Vector3 forearm, Vector3 palm, float flex, float tilt)
    {
        forearm = forearm.normalized;
        palm = Vector3.ProjectOnPlane(palm, forearm).normalized;
        Vector3 thumb = Quaternion.LookRotation(forearm, palm) * Vector3.right;
        Quaternion bend = Quaternion.AngleAxis(flex, Vector3.Cross(forearm, palm));
        Vector3 fingers = bend * forearm;
        palm = bend * palm;
        fingers = Quaternion.AngleAxis(tilt, Vector3.Cross(fingers, -thumb)) * fingers;
        Vector3 elbow = new Vector3(0.18f, 0f, 0f) + upper.normalized * UpperArm;
        return new Pose { Name = name, Elbow = elbow, Wrist = elbow + forearm * Forearm, Fingers = fingers, Palm = palm };
    }

    private static Vector3 V(double x, double y, double z) => new((float)x, (float)y, (float)z);

    // A right arm, with the shoulder in the middle: X is out to the side, Y is up and Z is ahead.
    private static readonly Pose[] Poses =
    {
        P("hanging", V(0.12f, -1, -0.05f), V(0.05f, -1, 0.3f), V(-1, 0, 0), 5, 5),
        P("hanging, bent", V(0.15f, -1, -0.1f), V(-0.05f, -0.7f, 0.7f), V(-1, 0, 0), 0, 5),
        P("elbows at sides", V(0.12f, -1, -0.05f), V(-0.1f, 0, 1), V(-1, -0.2f, 0), 0, 0),
        P("hands at belly", V(0.2f, -1, -0.05f), V(-0.6f, -0.25f, 0.75f), V(-0.6f, -0.4f, -0.5f), 0, 5),
        P("pointing laser", V(0.2f, -1, 0.15f), V(-0.15f, 0.1f, 1), V(-1, -0.4f, 0), 0, 0),
        P("reading menu", V(0.2f, -1, 0.25f), V(-0.15f, 0.5f, 0.9f), V(-1, -0.2f, 0), 0, 5),
        P("belt right", V(0.25f, -1, 0.0f), V(-0.15f, -0.55f, 0.8f), V(-0.8f, -0.6f, -0.3f), 10, 10),
        P("belt middle", V(0.25f, -1, 0.1f), V(-0.65f, -0.45f, 0.6f), V(-0.3f, -0.7f, -0.6f), 10, 5),
        P("looking at palm", V(0.2f, -0.9f, 0.45f), V(-0.35f, 0.8f, 0.5f), V(0, 0.3f, -1), 0, 0),
        P("looking at back", V(0.35f, -0.8f, 0.5f), V(-0.4f, 0.75f, 0.5f), V(0, -0.3f, 1), 0, 0),
        P("wristwatch", V(0.45f, -0.8f, 0.45f), V(-0.95f, 0.25f, 0.2f), V(-0.1f, -0.7f, -0.6f), 0, 0),
        P("both hands up", V(0.9f, -0.2f, 0.2f), V(0.0f, 1, 0.15f), V(0, 0, 1), 0, 0),
        P("hands up, bent", V(0.6f, -0.7f, 0.3f), V(0.1f, 1, 0.25f), V(-0.2f, 0, 1), -10, 0),
        P("reach ahead", V(0.05f, -0.25f, 1), V(-0.05f, 0.05f, 1), V(-0.6f, -0.8f, 0), 0, 10),
        P("reach ahead bent", V(0.25f, -0.75f, 0.6f), V(-0.15f, 0.25f, 1), V(-0.4f, -0.9f, 0), 0, 5),
        P("reach up", V(0.35f, 0.75f, 0.5f), V(-0.05f, 1, 0.2f), V(0, -0.2f, 1), 0, 10),
        P("climb high", V(0.45f, 0.2f, 0.75f), V(-0.1f, 1, 0.4f), V(0, -0.2f, 1), 0, 5),
        P("climb middle", V(0.5f, -0.5f, 0.65f), V(-0.15f, 0.75f, 0.65f), V(0, -0.5f, 1), -15, 5),
        P("reach side", V(1, -0.2f, 0.1f), V(1, 0.05f, 0.3f), V(0, -1, 0.2f), 0, 5),
        P("across chest", V(0.35f, -0.6f, 0.7f), V(-0.95f, 0.2f, 0.1f), V(0, -0.4f, -1), 0, 0),
        P("eating", V(0.35f, -0.85f, 0.4f), V(-0.55f, 0.85f, 0.05f), V(-0.4f, 0.3f, -0.8f), 20, 0),
        P("behind shoulder", V(0.6f, 0.55f, 0.35f), V(-0.35f, 0.3f, -0.9f), V(-0.4f, -0.8f, 0.1f), 15, 0),
        P("reach to floor", V(0.1f, -1, 0.45f), V(-0.05f, -0.9f, 0.45f), V(-0.4f, 0.1f, -0.9f), 10, 10),
        P("belly, wrists droop", V(0.2f, -1, 0.0f), V(-0.35f, -0.3f, 0.85f), V(-0.7f, -0.5f, -0.2f), 10, 28),
        P("hip front", V(0.2f, -1, 0.05f), V(-0.2f, -0.75f, 0.6f), V(-0.8f, -0.2f, -0.5f), 10, 20),
        P("hip side", V(0.3f, -1, -0.25f), V(0.0f, -0.8f, 0.55f), V(-1, 0, -0.2f), 0, 15),
        P("behind hip", V(0.3f, -0.85f, -0.5f), V(-0.1f, -0.95f, -0.1f), V(-0.6f, 0, -0.8f), 0, 5),
        P("behind back", V(0.3f, -0.85f, -0.55f), V(-0.9f, -0.2f, -0.2f), V(0, 0.2f, -1), 0, 0),
        P("low across", V(0.2f, -0.85f, 0.45f), V(-0.85f, -0.4f, 0.3f), V(-0.2f, -0.3f, -0.9f), 5, 5),
        P("chest centre", V(0.4f, -0.85f, 0.3f), V(-0.8f, 0.3f, 0.55f), V(-0.2f, -0.7f, -0.6f), 0, 5),
        P("face centre", V(0.45f, -0.7f, 0.55f), V(-0.7f, 0.75f, 0.3f), V(-0.4f, 0.1f, -0.9f), 5, 0),
        P("face ahead", V(0.3f, -0.45f, 0.8f), V(-0.3f, 0.75f, 0.6f), V(-0.4f, 0, 0.8f), 0, 5),
        P("top of head", V(0.8f, 0.35f, 0.3f), V(-0.8f, 0.7f, -0.1f), V(-0.3f, -0.9f, 0), 10, 0),
        P("overhead straight", V(0.15f, 1, 0.15f), V(0, 1, 0.1f), V(-0.5f, 0, 1), 0, 5),
        P("side low", V(0.55f, -0.85f, 0.05f), V(0.5f, -0.7f, 0.4f), V(-0.8f, -0.5f, 0), 0, 5),
        P("side middle", V(0.6f, -0.75f, 0.1f), V(0.55f, 0.1f, 0.8f), V(-0.5f, -0.8f, 0), 0, 5),
        P("side high", V(0.85f, 0.1f, 0.15f), V(0.35f, 0.9f, 0.2f), V(-0.2f, -0.1f, 1), 0, 5),
        P("wide forward", V(0.55f, -0.4f, 0.7f), V(0.35f, 0.0f, 0.9f), V(-0.6f, -0.8f, 0), 0, 5),
        P("across far", V(-0.05f, -0.35f, 0.9f), V(-0.95f, 0.05f, 0.3f), V(-0.1f, -0.6f, -0.8f), 0, 5),
        P("other shoulder", V(0.2f, -0.2f, 0.95f), V(-0.95f, 0.25f, -0.25f), V(0, -0.5f, -1), 10, 0),
        P("ground ahead", V(0.1f, -0.75f, 0.7f), V(-0.05f, -0.75f, 0.65f), V(-0.6f, -0.3f, -0.6f), 0, 15),
        P("climb wide", V(0.8f, -0.05f, 0.5f), V(0.2f, 0.9f, 0.4f), V(0, -0.3f, 1), 0, 5),
        P("climb low", V(0.35f, -0.85f, 0.35f), V(-0.05f, 0.3f, 0.95f), V(0, -0.9f, 0.5f), -20, 5),
        P("palm down ahead", V(0.35f, -0.9f, 0.15f), V(-0.15f, 0, 1), V(0, -1, 0), 0, 5),
        P("palm up ahead", V(0.05f, -1, 0.05f), V(0.05f, 0.05f, 1), V(0, 1, 0.1f), 0, 5)
    };

    private static void Solve(ArmSolver solver, Vector3 wrist, Quaternion hand, bool left = false) =>
        solver.Solve(left ? Mirror(Shoulder) : Shoulder, wrist, hand, ArmLength * UpperShare, ArmLength * (1f - UpperShare), Quaternion.identity, left,
            left ? Mirror(PalmAtRest) : PalmAtRest, Frame);

    private static Vector3 Mirror(Vector3 v) => new(-v.x, v.y, v.z);

    public static void Run(Tester test)
    {
        float total = 0f, worst = 0f, bent = 0f, uneven = 0f;
        foreach (Pose pose in Poses)
        {
            ArmSolver right = new(), left = new();
            Quaternion mirrored = Quaternion.LookRotation(Mirror(pose.Fingers), Mirror(pose.Palm));
            for (int i = 0; i < 60; i++)
            {
                Solve(right, pose.Wrist, pose.Hand);
                Solve(left, Mirror(pose.Wrist), mirrored, left: true);
            }
            float off = Vector3.Distance(right.Elbow, pose.Elbow);
            total += off;
            worst = Mathf.Max(worst, off);
            bent = Mathf.Max(bent, Vector3.Angle(pose.Wrist - right.Elbow, pose.Fingers));
            uneven = Mathf.Max(uneven, Vector3.Distance(Mirror(left.Elbow), right.Elbow));
        }
        test.Check("elbows are where real ones are", total / Poses.Length < 0.05f && worst < 0.08f, $"{total / Poses.Length * 100f:0.0} cm off on average, {worst * 100f:0.0} at worst");
        test.Check("wrists don't fold over", bent < 50f, $"{bent:0} degrees at most");
        test.Check("both arms bend the same way", uneven < 0.001f);

        TurningTheController(test);
        MovingAbout(test);
    }

    private static void TurningTheController(Tester test)
    {
        float moved = 0f;
        foreach (Pose pose in Poses)
        {
            foreach (Vector3 axis in new[] { pose.Fingers, pose.Palm, Vector3.Cross(pose.Fingers, pose.Palm) })
            {
                var solver = new ArmSolver();
                Vector3 start = default;
                for (int i = 0; i <= 144; i++)
                {
                    Solve(solver, pose.Wrist, Quaternion.AngleAxis(i * 2.5f, axis) * pose.Hand);
                    if (i == 0)
                        start = solver.Elbow;
                    moved = Mathf.Max(moved, Vector3.Distance(start, solver.Elbow));
                }
            }
        }
        test.Check("turning the controller leaves the elbow alone", moved < 0.005f, $"{moved * 100f:0.0} cm at most");
    }

    private static void MovingAbout(Tester test)
    {
        var random = new Random(3);
        var solver = new ArmSolver();
        Pose from = Poses[0];
        Solve(solver, from.Wrist, from.Hand);
        Vector3 elbow = solver.Elbow;
        Quaternion forearm = solver.Lower;
        float furthest = 0f;
        int frames = 0, spins = 0;
        for (int move = 0; move < 400; move++)
        {
            Pose to = Poses[random.Next(Poses.Length)];
            int steps = (int)(72f * (0.25f + Vector3.Distance(from.Wrist, to.Wrist) * 0.8f));
            for (int i = 1; i <= steps; i++)
            {
                float t = (float)i / steps;
                t = t * t * (3f - 2f * t);
                Solve(solver, Vector3.Lerp(from.Wrist, to.Wrist, t), Between(from.Hand, to.Hand, t));
                furthest = Mathf.Max(furthest, Vector3.Distance(elbow, solver.Elbow));
                spins += Quaternion.Angle(forearm, solver.Lower) > 15f ? 1 : 0;
                frames++;
                elbow = solver.Elbow;
                forearm = solver.Lower;
            }
            from = to;
        }
        test.Check("arms move smoothly", furthest < 0.15f && spins < frames / 500, $"{furthest * 100f:0} cm in a frame at most, {spins} sudden turns in {frames} frames");
    }

    /// <summary>Part of the way from one hand rotation to another: swing first, then roll.</summary>
    private static Quaternion Between(Quaternion a, Quaternion b, float t)
    {
        Vector3 from = a * Vector3.forward, to = b * Vector3.forward;
        Vector3 axis = Vector3.Cross(from, to);
        if (axis.magnitude < 0.0001f)
            axis = a * Vector3.up;
        float swing = Vector3.Angle(from, to);
        float roll = Vector3.SignedAngle(Quaternion.AngleAxis(swing, axis) * (a * Vector3.up), b * Vector3.up, to);
        Quaternion swung = Quaternion.AngleAxis(swing * t, axis);
        return Quaternion.AngleAxis(roll * t, swung * from) * (swung * a);
    }
}
