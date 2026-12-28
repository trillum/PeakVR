using UnityEngine;

namespace PeakVR.Game;

/// <summary>
/// How a hand is holding an item. PEAK marks one spot per hand on nearly everything, but in VR you can take hold of any
/// edge. The hand never moves: the item is turned and shifted, by as little as possible, until its surface sits in the
/// palm the way it would in a real one.
/// </summary>
public sealed class Grasp
{
    // Metres.
    /// <summary>This close to PEAK's own spot, that spot is what the player was going for.</summary>
    private const float SnapDistance = 0.07f;
    private const float SnapAngle = 40f;
    /// <summary>Thin enough to close a hand around.</summary>
    private const float Thin = 0.07f;
    /// <summary>Thick enough that the fingers can only lie on it.</summary>
    private const float Thick = 0.16f;
    /// <summary>From the middle of the hand to the skin of the palm.</summary>
    private const float PalmDepth = 0.015f;
    /// <summary>Further in than this from every side, a flat thing is being held by its face rather than its edge.</summary>
    private const float FingerLength = 0.06f;

    /// <summary>The item's rotation, relative to where the hand aims.</summary>
    public Quaternion Rotation { get; private set; }
    /// <summary>The point that sits in the middle of the hand, in the item's own space.</summary>
    public Vector3 Point { get; private set; }
    /// <summary>How far the fingers close around it.</summary>
    public float Curl { get; private set; }

    /// <summary>Works out a grip from where the hand is right now, or returns null to use PEAK's spot.</summary>
    public static Grasp Measure(Item item, int hand)
    {
        if (!VRSettings.HoldAnywhere || NeedsOwnSpot(item))
            return null;

        Vector3 middle = VRRig.HandPosition(hand);
        Quaternion aim = VRRig.ToWorld(XR.VRInput.Get(hand).AimRotation);
        Transform body = item.transform;
        Vector3 marked = body.position + body.rotation * VRItems.GripPoint(item, hand == 0, ScoutRig.For(Character.localCharacter), VRHands.PalmOffset * VRRig.Scale);
        if (item.transform.Find("Hand_R") && (marked - middle).magnitude < SnapDistance * VRRig.Scale && Quaternion.Angle(body.rotation, aim) < SnapAngle)
            return null;

        VRHands.GetAxes(hand, out Vector3 fingers, out Vector3 palm);
        if (!FindSurface(item, middle, fingers, palm, out Vector3 surface, out Vector3 inward))
            return null;

        float thickness = Exit(item, surface + inward * 0.002f, inward);
        if (thickness < Thick * VRRig.Scale)
            SlideToEdge(item, ref surface, ref inward, ref thickness);

        thickness /= VRRig.Scale;
        float depth = Mathf.Lerp(Mathf.Min(thickness, Thin) * 0.5f, 0f, Mathf.InverseLerp(Thin, Thick, thickness)) - PalmDepth;
        Vector3 point = surface + inward * (depth * VRRig.Scale);

        // An item belongs in front of the palm or the fingers, never on the back of the hand or beside the thumb.
        Vector3 side = Vector3.Cross(palm, fingers);
        Vector3 wanted = side * (Vector3.Dot(inward, side) * 0.3f)
                         + palm * Mathf.Max(Vector3.Dot(inward, palm), 0.35f)
                         + fingers * Mathf.Clamp(Vector3.Dot(inward, fingers), -0.25f, 0.9f);
        Quaternion rotation = Quaternion.FromToRotation(inward, wanted) * body.rotation;

        return new Grasp
        {
            Rotation = Quaternion.Inverse(aim) * rotation,
            Point = body.InverseTransformPoint(point),
            Curl = Mathf.Lerp(0.85f, 0.3f, Mathf.InverseLerp(0.02f, Thick, thickness))
        };
    }

    /// <summary>Things that get aimed, read or looked through only make sense one way round.</summary>
    private static bool NeedsOwnSpot(Item item) =>
        item.UIData.isShootable || item is Guidebook
        || item.GetComponent<Constructable>() || item.GetComponent<RopeShooter>() || item.GetComponent<RopeTier>()
        || item.GetComponent<VineShooter>() || item.GetComponent<ClimbingSpikeComponent>() || item.GetComponent<RescueHook>()
        || item.GetComponent<Actions_Binoculars>() || item.GetComponent<Action_RaycastDart>() || item.GetComponent<Peak.Action_RaycastSpawnSomething>()
        || item.GetComponent<Parasol>() || item.GetComponent<Glider>() || item.GetComponent<Peak.ParachuteItem>()
        || item.GetComponent<Balloon>() || item.GetComponent<FrogTongue>();

    private static bool IsSolid(Collider collider) => collider && collider.enabled && !collider.isTrigger && collider.gameObject.activeInHierarchy;

    private static bool FindSurface(Item item, Vector3 middle, Vector3 fingers, Vector3 palm, out Vector3 surface, out Vector3 inward)
    {
        surface = middle;
        inward = palm;
        float nearest = float.MaxValue;
        foreach (Collider collider in item.colliders)
        {
            if (!IsSolid(collider) || collider is MeshCollider { convex: false })
                continue;
            Vector3 point = collider.ClosestPoint(middle);
            float distance = (point - middle).magnitude;
            if (distance >= nearest)
                continue;
            nearest = distance;
            surface = point;
        }
        if (nearest == float.MaxValue)
            return false;
        if (nearest > 0.001f)
        {
            inward = (surface - middle) / nearest;
            return true;
        }

        // The hand is inside it. Come out the nearest side, but rather towards the back of the hand than through the fingers.
        Vector3 behind = -(palm * 0.8f + fingers * 0.6f).normalized;
        Vector3 side = Vector3.Cross(palm, fingers);
        float cheapest = float.MaxValue;
        for (int x = -1; x <= 1; x++)
        for (int y = -1; y <= 1; y++)
        for (int z = -1; z <= 1; z++)
        {
            if (x == 0 && y == 0 && z == 0)
                continue;
            Vector3 outward = (side * x + palm * y + fingers * z).normalized;
            float exit = Exit(item, middle, outward);
            float cost = exit - 0.04f * VRRig.Scale * Vector3.Dot(outward, behind);
            if (cost >= cheapest)
                continue;
            cheapest = cost;
            surface = middle + outward * exit;
            inward = -outward;
        }
        return true;
    }

    /// <summary>Nobody can hold a tray by the middle of its face, so go to the nearest rim instead.</summary>
    private static void SlideToEdge(Item item, ref Vector3 surface, ref Vector3 inward, ref float thickness)
    {
        Vector3 inside = surface + inward * (thickness * 0.5f);
        Vector3 across = Vector3.Cross(inward, Mathf.Abs(inward.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
        float shortest = float.MaxValue;
        Vector3 way = across;
        for (int i = 0; i < 12; i++)
        {
            Vector3 direction = Quaternion.AngleAxis(i * 30f, inward) * across;
            float exit = Exit(item, inside, direction);
            if (exit >= shortest)
                continue;
            shortest = exit;
            way = direction;
        }
        // Near enough to an edge already, or a small thing that fits in the hand whichever way it's taken.
        if (shortest < FingerLength * VRRig.Scale || shortest < thickness)
            return;
        surface = inside + way * shortest;
        inward = -way;
        // Fingers go over the rim, so what counts is still how thick the thing is there.
    }

    /// <summary>How far it is from a point inside the item to its outside.</summary>
    private static float Exit(Item item, Vector3 from, Vector3 direction)
    {
        float range = 3f * VRRig.Scale;
        float exit = 0f;
        var ray = new Ray(from + direction * range, -direction);
        foreach (Collider collider in item.colliders)
        {
            if (IsSolid(collider) && collider.Raycast(ray, out RaycastHit hit, range))
                exit = Mathf.Max(exit, range - hit.distance);
        }
        return exit;
    }
}
