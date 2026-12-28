using System;
using PeakVR.Game;
using UnityEngine;

namespace PeakVR.Tests;

/// <summary>Climbing has to feel heavy without ever throwing the player around.</summary>
public static class WeightTests
{
    private const float Frame = 1f / 72f;

    private static Hang Hands(int count, float rope = 0f) => new()
    {
        Hands = count, Swings = count == 1 || rope > 0f, Rope = rope, Weight = 1f, Scale = 1f
    };

    private static void Settle(HangingBody body, Hang hang, float seconds)
    {
        hang.Pull = Vector3.zero;
        for (float t = 0f; t < seconds; t += Frame)
            body.Step(hang, Frame);
    }

    public static void Run(Tester test)
    {
        Sagging(test);
        Pulling(test);
        Swinging(test);
        LettingGo(test);
        Catching(test);
        Bumping(test);
        Anything(test);
    }

    private static void Sagging(Tester test)
    {
        var body = new HangingBody();
        Settle(body, Hands(2), 2f);
        float two = -body.Offset.y;
        Settle(body, Hands(1), 2f);
        float one = -body.Offset.y;
        Hang loaded = Hands(1);
        loaded.Load = 1f;
        Settle(body, loaded, 2f);
        float heavy = -body.Offset.y;
        test.Check("hangs a little below two hands", two is > 0.02f and < 0.08f, $"{two * 100f:0.0} cm");
        test.Check("sinks when one hand lets go", one > two * 1.5f && one < 0.15f, $"{one * 100f:0.0} cm");
        test.Check("sinks more with a full backpack", heavy > one * 1.3f && heavy < 0.25f, $"{heavy * 100f:0.0} cm");

        Hang off = Hands(2);
        off.Weight = 0f;
        off.Pull = Vector3.up * 0.05f;
        body.Reset();
        body.Step(off, Frame);
        test.Check("weight can be turned off completely", body.Offset.magnitude < 0.0001f);
    }

    private static void Pulling(Tester test)
    {
        var body = new HangingBody();
        Hang hang = Hands(2);
        Settle(body, hang, 2f);
        float rest = body.Offset.y, behindAtStart = 0f, over = 0f, pulled = 0f, last = 0f;
        for (float t = 0f; t < 2f; t += Frame)
        {
            float s = Mathf.Clamp01(t / 0.4f);
            float target = 0.5f * s * s * (3f - 2f * s);
            hang.Pull = Vector3.up * (target - pulled);
            pulled = target;
            body.Step(hang, Frame);
            last = body.Offset.y - rest;
            behindAtStart = Mathf.Min(behindAtStart, last);
            over = Mathf.Max(over, last);
        }
        test.Check("a quick pull has to drag the body along", behindAtStart is < -0.03f and > -0.2f, $"{-behindAtStart * 100f:0.0} cm behind");
        test.Check("it carries on a little when the arms stop", over is > 0.002f and < 0.1f, $"{over * 100f:0.0} cm past");
        test.Check("it ends up where the hands put it", Mathf.Abs(last) < 0.005f, $"{last * 100f:0.0} cm off");
    }

    private static void Swinging(Tester test)
    {
        foreach (float rope in new[] { 0f, 3f, 8f })
        {
            var body = new HangingBody();
            Hang hang = Hands(rope > 0f ? 2 : 1, rope);
            Settle(body, hang, 1f);
            body.Catch(new Vector3(1.5f, 0f, 0f));
            float previous = 0f, firstCrossing = -1f, period = 0f, biggest = 0f, firstPeak = 0f;
            for (float t = 0f; t < 20f; t += Frame)
            {
                body.Step(hang, Frame);
                float x = body.Swing.x;
                biggest = Mathf.Max(biggest, x);
                if (firstPeak == 0f && x < previous)
                    firstPeak = previous;
                if (previous < 0f && x >= 0f)
                {
                    if (firstCrossing < 0f)
                        firstCrossing = t;
                    else if (period == 0f)
                        period = t - firstCrossing;
                }
                previous = x;
            }
            float real = 2f * MathF.PI * MathF.Sqrt((rope + HangingBody.ArmLength) / 9.81f);
            test.Check($"swings like a real pendulum, {rope:0} m of rope", Mathf.Abs(period - real) < real * 0.06f, $"{period:0.00} s, really {real:0.00} s");
            test.Check($"the swing never grows by itself, {rope:0} m of rope", biggest <= firstPeak * 1.001f, $"{firstPeak * 100f:0} cm out");
        }

        var hanging = new HangingBody();
        hanging.HangOut(new Vector3(0.5f, 0f, 0f), 4f, 1f);
        Vector3 hands = hanging.RopeShift(4f);
        test.Check("starts from where the rope really is", Mathf.Abs(hands.x - 0.5f) < 0.001f && hands.y > 0f, $"{hands}");
        Vector3 halfway = hanging.RopeShift(2f);
        test.Check("the rope stays straight above the hands", Mathf.Abs(halfway.x - 0.25f) < 0.001f);
    }

    private static void LettingGo(Tester test)
    {
        var body = new HangingBody();
        Hang hang = Hands(1, 4f);
        body.Catch(new Vector3(3f, 0f, 0f));
        float worst = 0f;
        Vector3 before = body.Offset;
        for (int i = 0; i < 300; i++)
        {
            body.Step(hang, 1f / 240f);
            Vector3 measured = (body.Offset - before) * 240f;
            before = body.Offset;
            if (i > 5)
                worst = Mathf.Max(worst, (measured - body.Velocity).magnitude);
        }
        test.Check("lets go at the speed it was really moving", worst < 0.1f, $"{worst:0.000} m/s off");
    }

    private static void Catching(Tester test)
    {
        var body = new HangingBody();
        body.Catch(new Vector3(0f, -4f, 0f));
        float lowest = 0f;
        for (float t = 0f; t < 2f; t += Frame)
        {
            body.Step(Hands(2), Frame);
            lowest = Mathf.Min(lowest, body.Offset.y);
        }
        test.Check("catching a fall dips and recovers", lowest is < -0.08f and >= -0.301f && body.Offset.y > -0.08f, $"{-lowest * 100f:0} cm");
    }

    private static void Bumping(Tester test)
    {
        // A wall 30 cm to the side of someone swinging into it on a rope.
        var body = new HangingBody();
        body.Catch(new Vector3(3f, 0f, 0f));
        float deepest = 0f, hardest = 0f;
        for (float t = 0f; t < 6f; t += Frame)
        {
            body.Step(Hands(2, 5f), Frame);
            float into = body.Offset.x - 0.3f;
            if (into > 0f)
                hardest = Mathf.Max(hardest, body.Bump(Vector3.right * -into));
            deepest = Mathf.Max(deepest, body.Offset.x - 0.3f);
        }
        test.Check("bounces off walls instead of going in", deepest < 0.002f && hardest > 1f, $"hit at {hardest:0.0} m/s");
    }

    private static void Anything(Tester test)
    {
        var random = new Random(5);
        float Next() => (float)random.NextDouble() * 2f - 1f;
        var body = new HangingBody();
        float furthest = 0f;
        bool sane = true;
        for (int i = 0; i < 60000; i++)
        {
            Hang hang = Hands(random.Next(1, 3), random.Next(3) == 0 ? (float)random.NextDouble() * 10f : 0f);
            hang.Standing = random.Next(4) == 0;
            hang.Load = (float)random.NextDouble();
            hang.Weight = (float)random.NextDouble();
            hang.Pull = new Vector3(Next(), Next(), Next()) * 0.1f;
            hang.Push = new Vector3(Next(), Next(), Next()) * 12f;
            body.Step(hang, 0.005f + (float)random.NextDouble() * 0.045f);
            Vector3 offset = body.Offset - body.Swing;
            sane &= !float.IsNaN(offset.x + body.Velocity.x + body.Velocity.y);
            if (hang.Rope == 0f)
                furthest = Mathf.Max(furthest, body.Swing.magnitude);
        }
        test.Check("nothing a player does can break it", sane && furthest < 0.91f, $"{furthest:0.00} m out at most without a rope");
    }
}
