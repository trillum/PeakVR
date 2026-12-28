using System.Collections.Generic;
using UnityEngine;

namespace PeakVR.Game;

/// <summary>
/// Makes a rope swing with whoever hangs on it. PEAK's ropes take a climber's weight but always hang straight down, so
/// this bends the rope as it's drawn, and as it's sent to other players when it belongs to this one.
/// </summary>
public static class RopeSwing
{
    /// <summary>A rope hangs from the first place it isn't close to upright, like the edge it goes over.</summary>
    private const float Upright = 0.85f;
    private const float SearchStep = 0.25f;
    private const float FadeTime = 5f;

    private static readonly HangingBody Loose = new();
    private static readonly List<Vector3> Unbent = new();

    private static HangingBody body;
    private static RopeBoneVisualizer drawn;
    private static float pivot;
    private static float lowest;
    private static float fade;

    /// <summary>The rope that's swinging, which may have been let go of a moment ago.</summary>
    public static Rope Rope { get; private set; }

    /// <summary>True while someone is hanging on it.</summary>
    public static bool Held => body != null && body != Loose;
    private static float Strength => Held ? 1f : Utils.SmoothStep01(fade);
    private static Vector3 Pivot => Rope.climbingAPI.GetPosition(pivot);

    /// <summary>Takes hold of a rope, wherever it has swung to.</summary>
    public static void Take(Rope rope, float percent, HangingBody climber)
    {
        // It would swing upside down.
        if (rope.antigrav)
        {
            Forget();
            return;
        }

        Vector3 swungOut = rope == Rope ? ShiftAt(rope, rope.climbingAPI.GetPosition(percent)) : Vector3.zero;
        Restore();
        Rope = rope;
        body = climber;
        pivot = FindPivot(rope, percent);
        lowest = Below(rope.climbingAPI.GetPosition(percent));
        climber.HangOut(swungOut, lowest, VRRig.Scale);
    }

    /// <summary>Carries on swinging with nobody on it, for a while.</summary>
    public static void LetGo()
    {
        if (!Held)
            return;
        Loose.CopyFrom(body);
        body = Loose;
        fade = 1f;
    }

    private static void Forget()
    {
        Restore();
        Rope = null;
        body = null;
    }

    /// <summary>How much rope there is between a point on it and where it hangs from.</summary>
    public static float Below(Vector3 point) => Rope ? Mathf.Max(Pivot.y - point.y, 0f) : 0f;

    /// <summary>The rope is straight down to the lowest hand on it, and hangs loose from there.</summary>
    public static void HoldAt(float below) => lowest = below;

    /// <summary>How far this rope has swung out at a point along it.</summary>
    public static Vector3 ShiftAt(Rope rope, Vector3 point) =>
        rope && rope == Rope && body != null ? body.RopeShift(Mathf.Min(Below(point), lowest)) * Strength : Vector3.zero;

    public static Vector3 PointAt(Rope rope, float percent)
    {
        Vector3 point = rope.climbingAPI.GetPosition(percent);
        return point + ShiftAt(rope, point);
    }

    private static float FindPivot(Rope rope, float percent)
    {
        RopeClimbingAPI points = rope.climbingAPI;
        float step = SearchStep / Mathf.Max(rope.GetTotalLength(), SearchStep);
        // Ropes can be strung either way up.
        if (points.GetPosition(percent + step).y < points.GetPosition(percent - step).y)
            step = -step;

        Vector3 last = points.GetPosition(percent);
        for (float next = percent + step; next is >= 0f and <= 1f; next += step)
        {
            Vector3 point = points.GetPosition(next);
            Vector3 way = point - last;
            // PEAK has a few spots along a rope that are in the same place.
            if (way.magnitude > 0.01f && way.normalized.y < Upright)
                break;
            percent = next;
            last = point;
        }
        return percent;
    }

    /// <summary>Bends the drawn rope. Runs after PEAK has laid it out for this frame.</summary>
    public static void Tick(float dt)
    {
        Restore();
        if (body == null)
            return;
        if (!Rope || !Rope.IsActive())
        {
            Forget();
            return;
        }

        if (!Held)
        {
            fade -= dt / FadeTime;
            if (fade <= 0f)
            {
                Forget();
                return;
            }
            Loose.Step(new Hang { Hands = 1, Swings = true, Rope = lowest, Scale = VRRig.Scale }, Mathf.Min(dt, 0.05f));
        }

        RopeBoneVisualizer visualizer = Rope.ropeBoneVisualizer;
        if (!visualizer || visualizer.bones == null)
            return;
        drawn = visualizer;
        foreach (Transform bone in visualizer.bones)
            Unbent.Add(bone.position);
        // PEAK keeps them deepest first, so going backwards moves parents before their children.
        for (int i = Unbent.Count - 1; i >= 0; i--)
            visualizer.bones[i].position = Unbent[i] + ShiftAt(Rope, Unbent[i]);
    }

    /// <summary>
    /// Straightens the rope out again. PEAK doesn't lay every rope out every frame, and bending one twice would send it flying.
    /// </summary>
    public static void Restore()
    {
        if (drawn && drawn.bones != null && drawn.bones.Count == Unbent.Count)
        {
            for (int i = Unbent.Count - 1; i >= 0; i--)
                drawn.bones[i].position = Unbent[i];
        }
        drawn = null;
        Unbent.Clear();
    }

    /// <summary>Bends the rope other players are about to be sent.</summary>
    public static void Bend(Rope rope, RopeSyncData data)
    {
        // PEAK stops updating old ropes for others almost entirely, and one frozen mid-swing would look wrong.
        if (rope != Rope || data.updateVisualizerManually || data.segments == null)
            return;
        for (int i = 0; i < data.segments.Length; i++)
        {
            Vector3 point = data.segments[i].position;
            data.segments[i].position = point + ShiftAt(rope, point);
        }
    }
}
