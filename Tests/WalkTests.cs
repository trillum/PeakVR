using System;
using PeakVR.Game;
using UnityEngine;

namespace PeakVR.Tests;

/// <summary>Walks a simple stand-in for PEAK's scout after a player walking around their room.</summary>
public static class WalkTests
{
    // A Quest 2's frame rate, PEAK's physics rate, and how PEAK pushes and slows a scout.
    private const float Frame = 1f / 72f, PhysicsStep = 0.02f, Force = 25f, Drag = 0.85f;
    private const float Scale = 0.93f;
    private const float Slack = 0.12f;

    private struct Result
    {
        public float FurthestBehind, EndsBehind, ViewPushed, Body;
        public int Starts;
    }

    public static void Run(Tester test)
    {
        Result r = Walk(t => X(0.04f * MathF.Sin(t * 2f)), 8f);
        test.Check("swaying on the spot isn't a step", r.Starts == 0);

        r = Walk(t => X(0.4f * Ease((t - 0.5f) / 0.6f)), 4f);
        test.Check("the scout follows a step", r.Starts == 1 && r.EndsBehind < 0.05f && r.ViewPushed < 0.02f, Say(r));

        r = Walk(t => X(2f * Ease((t - 0.5f) / 2.2f)), 6f);
        test.Check("the scout follows a walk across the room", r.EndsBehind < 0.05f && r.FurthestBehind < 0.25f && r.ViewPushed < 0.02f, Say(r));

        r = Walk(t => X(1.5f * Ease((t - 0.5f) / 0.8f)), 5f);
        test.Check("it catches up with a dash", r.EndsBehind < 0.05f && r.FurthestBehind < 0.5f && r.ViewPushed < 0.03f, Say(r));

        r = Walk(t => new Vector3(MathF.Sin(t * 1.2f) * 0.6f, 0f, 0.6f - 0.6f * MathF.Cos(t * 1.2f)), 10f);
        test.Check("it follows round in a circle", r.FurthestBehind < 0.25f && r.ViewPushed < 0.03f, Say(r));

        r = Walk(t => X(1.2f * Ease((t - 0.5f) / 1.5f)), 5f, strength: 0.55f);
        test.Check("it keeps up under a heavy load", r.EndsBehind < 0.05f && r.ViewPushed < 0.03f, Say(r));

        r = Walk(t => X(1f * Ease((t - 0.5f) / 1.2f)), 4f, wall: 0.5f);
        test.Check("it stops at a wall", r.Body < 0.51f, $"{r.Body * 100f:0} cm along");
    }

    private static Result Walk(Func<float, Vector3> head, float seconds, float strength = 1f, float wall = float.MaxValue)
    {
        var walker = new StepWalker();
        var result = new Result();
        float pace = Force / 60f / (1f - Drag);
        Vector3 body = default, velocity = default, input = default, steps = default, stepsBefore = default;
        Vector3 bodyBefore = default, stepFrom = default, smooth = default, origin = default, headVelocity = default, lastHead = head(0f) * Scale;
        bool pending = false, walking = false;
        float physicsTime = 0f;

        void Count()
        {
            if (pending)
                steps += walker.Credit(body - stepFrom, pace, PhysicsStep);
            pending = false;
        }

        for (float t = 0f; t < seconds; t += Frame)
        {
            for (; physicsTime <= t; physicsTime += PhysicsStep)
            {
                Count();
                bodyBefore = body - steps;
                stepsBefore = steps;
                stepFrom = body;
                walker.Advance(input);
                pending = true;
                velocity = velocity * Drag + input * (Force / 60f * strength);
                Vector3 next = body + velocity * PhysicsStep;
                if (next.x > wall)
                    velocity = default;
                else
                    body = next;
            }
            Count();

            // The view follows the body, except for the steps the player made themselves.
            float blend = Mathf.Clamp01((t - (physicsTime - PhysicsStep)) / PhysicsStep);
            Vector3 real = head(t) * Scale;
            headVelocity = Vector3.Lerp(headVelocity, (real - lastHead) / Frame, 1f - MathF.Exp(-12f * Frame));
            lastHead = real;
            Vector3 lastSmooth = smooth;
            smooth = Vector3.Lerp(smooth, Vector3.Lerp(bodyBefore, body - steps, blend), 1f - MathF.Exp(-14f * Frame));
            origin += smooth - lastSmooth;

            Vector3 offset = origin + real - (smooth + Vector3.Lerp(stepsBefore, steps, blend));
            input = Vector3.MoveTowards(input, walker.Follow(offset, headVelocity, Slack, pace, Scale), 20f * Frame);

            result.EndsBehind = offset.magnitude / Scale;
            result.FurthestBehind = Mathf.Max(result.FurthestBehind, result.EndsBehind);
            result.ViewPushed = Mathf.Max(result.ViewPushed, origin.magnitude);
            result.Starts += walker.Walking && !walking ? 1 : 0;
            walking = walker.Walking;
        }
        result.Body = body.x;
        return result;
    }

    private static string Say(Result r) =>
        $"{r.FurthestBehind * 100f:0} cm behind at most, {r.EndsBehind * 100f:0.0} at the end, view pushed {r.ViewPushed * 100f:0.0} cm";

    private static Vector3 X(float x) => new(x, 0f, 0f);

    private static float Ease(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }
}
