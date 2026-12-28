using System;
using System.Collections.Generic;
using PeakVR.Game;
using UnityEngine;

namespace PeakVR.Tests;

/// <summary>Hands stop at solid things, slide along them, and never get lost behind them.</summary>
public static class HandTests
{
    private const float Radius = 0.045f;

    /// <summary>A world made of boxes, with the player's eyes at a fixed place.</summary>
    private sealed class Boxes : IHandWorld
    {
        public readonly List<(Vector3 Middle, Vector3 Half)> All = new();
        public Vector3 Eyes = new(0f, 1.6f, -0.5f);

        public float Distance(Vector3 p, out Vector3 normal)
        {
            float best = float.MaxValue;
            normal = Vector3.up;
            foreach ((Vector3 middle, Vector3 half) in All)
            {
                Vector3 d = p - middle;
                var q = new Vector3(Mathf.Abs(d.x) - half.x, Mathf.Abs(d.y) - half.y, Mathf.Abs(d.z) - half.z);
                var outside = new Vector3(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f), Mathf.Max(q.z, 0f));
                float distance = outside.magnitude + Mathf.Min(Mathf.Max(q.x, Mathf.Max(q.y, q.z)), 0f);
                if (distance >= best)
                    continue;
                best = distance;
                Vector3 way = outside.sqrMagnitude > 1e-12f ? outside
                    : q.x > q.y && q.x > q.z ? Vector3.right : q.y > q.z ? Vector3.up : Vector3.forward;
                normal = new Vector3(way.x * Mathf.Sign(d.x), way.y * Mathf.Sign(d.y), way.z * Mathf.Sign(d.z)).normalized;
            }
            return best;
        }

        public bool Sweep(Vector3 from, Vector3 direction, float distance, float radius, out float travelled, out Vector3 normal)
        {
            travelled = 0f;
            for (int i = 0; i < 200; i++)
            {
                float room = Distance(from + direction * travelled, out normal) - radius;
                if (room < 0.0002f)
                {
                    // Like Unity, moving away from something it already touches isn't a hit.
                    if (Vector3.Dot(direction, normal) < 0f)
                        return true;
                    room = 0.0005f;
                }
                travelled += room;
                if (travelled >= distance)
                    break;
            }
            normal = default;
            travelled = distance;
            return false;
        }

        public bool PushOut(Vector3 at, float radius, out Vector3 push)
        {
            float inside = radius - Distance(at, out Vector3 normal);
            push = normal * inside;
            return inside > 0.0001f;
        }

        public bool IsOpen(Vector3 at, float radius) =>
            Distance(at, out _) > radius && !Sweep(Eyes, (at - Eyes).normalized, (at - Eyes).magnitude, 0.001f, out _, out _);
    }

    private static Boxes Room(params (Vector3, Vector3)[] boxes)
    {
        var world = new Boxes();
        world.All.AddRange(boxes);
        return world;
    }

    private static readonly (Vector3, Vector3) Floor = (new Vector3(0f, -1f, 0f), new Vector3(10f, 1f, 10f));
    private static readonly (Vector3, Vector3) Wall = (new Vector3(0f, 0f, 2f), new Vector3(10f, 10f, 1f)); // its face is at z = 1
    private static readonly (Vector3, Vector3) Side = (new Vector3(2f, 0f, 0f), new Vector3(1f, 10f, 10f)); // its face is at x = 1

    public static void Run(Tester test)
    {
        Boxes world = Room(Floor, Wall);
        var hand = new SolidHand();
        Vector3 real = new(0f, 1f, 0.5f);
        hand.Move(real, world.Eyes, Radius, world, 1f / 72f);
        hand.Restart();
        hand.Move(new Vector3(0f, 1f, 1.3f), world.Eyes, Radius, world, 1f / 72f);
        test.Check("a hand that appears inside a wall comes out on the player's side", hand.Position.z < 1f - Radius + 0.001f, $"{hand.Position}");
        hand.Restart();
        hand.Move(real, world.Eyes, Radius, world, 1f / 72f);
        test.Check("a free hand is exactly where the controller is", (hand.Position - real).magnitude < 0.0001f && !hand.Touching);

        for (int i = 0; i <= 40; i++)
            hand.Move(real = new Vector3(0f, 1f, 0.5f + i * 0.02f), world.Eyes, Radius, world, 1f / 72f);
        test.Check("stops at a wall", Mathf.Abs(hand.Position.z - (1f - Radius)) < 0.006f && hand.Touching, $"{(1f - hand.Position.z) * 100f:0.0} cm from it");
        test.Check("knows how hard it's being pushed", hand.Pushed.z < -0.3f && hand.Normal.z < -0.99f, $"{-hand.Pushed.z * 100f:0} cm in");

        for (int i = 0; i <= 40; i++)
            hand.Move(real = new Vector3(i * 0.02f, 1f + i * 0.01f, 1.2f), world.Eyes, Radius, world, 1f / 72f);
        test.Check("slides along the wall with the controller",
            Mathf.Abs(hand.Position.x - real.x) < 0.01f && Mathf.Abs(hand.Position.y - real.y) < 0.01f, $"{hand.Position}");

        for (int i = 0; i <= 20; i++)
            hand.Move(real = new Vector3(0.8f, 1.4f, 1.2f - i * 0.02f), world.Eyes, Radius, world, 1f / 72f);
        test.Check("comes off the wall again", (hand.Position - real).magnitude < 0.0001f && !hand.Touching);

        // Into a corner: it has to stay put instead of rattling between the two walls.
        world = Room(Floor, Wall, Side);
        hand.Restart();
        for (int i = 0; i <= 60; i++)
            hand.Move(new Vector3(0.6f + i * 0.01f, 1f, 0.6f + i * 0.01f), world.Eyes, Radius, world, 1f / 72f);
        Vector3 still = hand.Position;
        float rattle = 0f;
        for (int i = 0; i < 30; i++)
            rattle = Mathf.Max(rattle, (hand.Move(new Vector3(1.2f, 1f, 1.2f), world.Eyes, Radius, world, 1f / 72f) - still).magnitude);
        test.Check("sits still in a corner", rattle < 0.002f && still.x < 1f && still.z < 1f, $"{rattle * 1000f:0.0} mm");

        // A thin wall the controller goes straight through, and then round the end of.
        world = Room((new Vector3(1.5f, 1f, 1f), new Vector3(1f, 2f, 0.02f)));
        hand.Restart();
        for (int i = 0; i <= 40; i++)
            hand.Move(new Vector3(0.8f, 1f, 0.7f + i * 0.02f), world.Eyes, Radius, world, 1f / 72f);
        test.Check("doesn't pop out of the far side of a thin wall", hand.Position.z < 1f, $"{hand.Position}");
        for (int i = 0; i <= 60; i++)
            hand.Move(real = new Vector3(0.8f - i * 0.02f, 1f, 1.5f), world.Eyes, Radius, world, 1f / 72f);
        test.Check("finds the controller again once it's in view", (hand.Position - real).magnitude < 0.001f, $"{hand.Position}");

        Anything(test);
    }

    private static void Anything(Tester test)
    {
        var random = new Random(9);
        float Next() => (float)random.NextDouble() * 2f - 1f;
        Boxes world = Room(Floor, Wall, Side, (new Vector3(0f, 0.6f, 0.4f), new Vector3(0.2f, 0.1f, 0.2f)), (new Vector3(-0.5f, 1.2f, 0.8f), new Vector3(0.1f, 0.4f, 0.1f)));
        var hand = new SolidHand();
        Vector3 real = new(0f, 1.2f, 0f), velocity = default;
        float deepest = 0f, longest = 0f;
        int rescues = 0;
        for (int i = 0; i < 40000; i++)
        {
            velocity = velocity * 0.9f + new Vector3(Next(), Next(), Next()) * 0.012f;
            real += velocity;
            Vector3 home = new Vector3(0f, 0.9f, 0.4f) - real;
            real += home * 0.01f;
            Vector3 before = hand.Position;
            bool open = world.IsOpen(real, Radius);
            // Over a metre from the controller, it's meant to give up and start again from the player.
            bool rescue = i == 0 || (real - before).magnitude > 25f * Radius;
            rescues += rescue ? 1 : 0;
            hand.Move(real, world.Eyes, Radius, world, 1f / 72f);
            if (!open)
                deepest = Mathf.Max(deepest, Radius - world.Distance(hand.Position, out _));
            if (!rescue && !open)
                longest = Mathf.Max(longest, (hand.Position - before).magnitude);
        }
        test.Check("never ends up inside anything", deepest < 0.004f, $"{deepest * 1000f:0.0} mm at most");
        test.Check("never jumps while it's touching", longest < 0.35f, $"{longest * 100f:0} cm in a frame at most, {rescues} rescues in 40000 frames");
    }
}
