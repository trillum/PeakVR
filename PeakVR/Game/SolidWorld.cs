using UnityEngine;

namespace PeakVR.Game;

/// <summary>
/// The things in PEAK's world a hand can't go through: the mountain, and whatever stands on it. Items, backpacks and
/// players don't count, and neither does anything made for holding on to.
/// </summary>
public sealed class SolidWorld : IHandWorld
{
    public static readonly SolidWorld Instance = new();

    private static readonly RaycastHit[] Hits = new RaycastHit[24];
    private static readonly Collider[] Overlaps = new Collider[24];
    private static readonly int Mask = HelperFunctions.terrainMapMask | HelperFunctions.DefaultMask;
    private static SphereCollider probe;

    /// <summary>A ball to measure overlaps with. Unity can only do that with a collider that really exists.</summary>
    public static SphereCollider Probe(float radius)
    {
        if (!probe)
        {
            // Measuring takes its own position, so this waits far below the world where it can't touch anything.
            var holder = new GameObject("PeakVR Probe") { layer = LayerMask.NameToLayer("Ignore Raycast") };
            holder.transform.position = Vector3.down * 10000f;
            Object.DontDestroyOnLoad(holder);
            probe = holder.AddComponent<SphereCollider>();
            probe.isTrigger = true;
        }
        probe.radius = radius;
        return probe;
    }

    private static bool IsSolid(Collider collider) =>
        !collider.GetComponentInParent<Item>() && !collider.GetComponentInParent<Character>() && !collider.GetComponentInParent<RopeSegment>()
        && !collider.GetComponentInParent<JungleVine>() && !collider.GetComponentInParent<ClimbHandle>();

    public bool Sweep(Vector3 from, Vector3 direction, float distance, float radius, out float travelled, out Vector3 normal)
    {
        int count = Physics.SphereCastNonAlloc(from, radius, direction, Hits, distance, Mask, QueryTriggerInteraction.Ignore);
        return Nearest(count, distance, out travelled, out normal);
    }

    private static bool Nearest(int count, float distance, out float travelled, out Vector3 normal)
    {
        travelled = distance;
        normal = default;
        bool hit = false;
        for (int i = 0; i < count; i++)
        {
            // Zero means it was already touching when the move started, which PushOut deals with.
            if (Hits[i].distance <= 0f || Hits[i].distance > travelled || !IsSolid(Hits[i].collider))
                continue;
            hit = true;
            travelled = Hits[i].distance;
            normal = Hits[i].normal;
        }
        return hit;
    }

    public bool PushOut(Vector3 at, float radius, out Vector3 push)
    {
        push = Vector3.zero;
        int count = Physics.OverlapSphereNonAlloc(at, radius, Overlaps, Mask, QueryTriggerInteraction.Ignore);
        if (count == 0)
            return false;
        SphereCollider ball = Probe(radius);
        for (int i = 0; i < count; i++)
        {
            Collider other = Overlaps[i];
            if (IsSolid(other) && Physics.ComputePenetration(ball, at + push, Quaternion.identity, other, other.transform.position, other.transform.rotation, out Vector3 direction, out float depth))
                push += direction * depth;
        }
        return push.sqrMagnitude > 1e-10f;
    }

    public bool IsOpen(Vector3 at, float radius)
    {
        if (PushOut(at, radius, out _))
            return false;
        Vector3 look = at - VRRig.Head;
        float distance = look.magnitude;
        int count = Physics.RaycastNonAlloc(VRRig.Head, look / Mathf.Max(distance, 0.001f), Hits, distance, Mask, QueryTriggerInteraction.Ignore);
        return !Nearest(count, distance, out _, out _);
    }
}
