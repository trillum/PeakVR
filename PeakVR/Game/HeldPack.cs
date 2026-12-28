using System.Collections.Generic;
using UnityEngine;

namespace PeakVR.Game;

/// <summary>
/// A backpack carried by its top handle. To PEAK it's still being worn, so everything in it keeps working and nothing
/// has to be picked up or dropped just to look inside. Only the model moves.
/// </summary>
public sealed class HeldPack
{
    private const float SwingLength = 0.35f;
    private const float SwingDamping = 4f;
    private const float Gravity = 9.81f;
    private const float FlightTime = 0.2f;
    /// <summary>From the middle of the hand to a bar the fingers are closed around, in metres.</summary>
    private const float HandleDepth = 0.03f;

    /// <summary>
    /// Where the handles are, measured from PEAK's own models: the loop on top of the backpack, and the rim that goes
    /// against the wearer's back on the others. In all of them up is +Y and the front of the pack is -Z.
    /// </summary>
    private static readonly Dictionary<BackpackSlot.BackpackType, Vector3> Handles = new()
    {
        [BackpackSlot.BackpackType.Backpack] = new Vector3(0f, 0.725f, 0.385f),
        [BackpackSlot.BackpackType.Fannypack] = new Vector3(0f, 0.24f, 0.3f),
        [BackpackSlot.BackpackType.Jetpack] = new Vector3(0f, 0.7f, 0.39f),
        [BackpackSlot.BackpackType.Rocketpack] = new Vector3(0f, 0.93f, 0.19f)
    };

    private readonly BackpackOnBackVisuals visuals;
    private readonly Transform model;
    private readonly Vector3 homePosition;
    private readonly Quaternion homeRotation;
    private readonly List<Collider> softened = new();
    private readonly List<Collider> disabled = new();

    private Vector3 center;
    private Vector3 handle;
    private Quaternion fix = Quaternion.identity;
    private Vector3 weight;
    private Vector3 weightVelocity;
    private Vector3 facing = Vector3.forward;
    private bool placed;
    private float flight;
    private Vector3 flightFrom;

    public Vector3 Center => model.TransformPoint(center);
    public Vector3 Handle => model.TransformPoint(handle);

    /// <summary>True when the scout has a backpack on, rather than out in both hands the way PEAK does it.</summary>
    public static bool IsWorn(Character character)
    {
        if (!character.player || character.player.backpackSlot.IsEmpty())
            return false;
        var selected = character.refs.items.currentSelectedSlot;
        return !(selected.IsSome && selected.Value == Player.BACKPACKSLOTINDEX);
    }

    /// <param name="from">Where the middle of the pack was before the hand took it, so it can be seen coming.</param>
    public HeldPack(Character character, Vector3? from = null)
    {
        visuals = character.refs.backpackHandler.activeBackpackVisuals;
        model = visuals.transform;
        homePosition = model.localPosition;
        homeRotation = model.localRotation;
        Measure(character);
        flightFrom = from ?? Center;

        // The pack hangs off the scout's physics body, so a solid one would shove its wearer around. As triggers,
        // friends can still open it.
        foreach (Collider collider in model.GetComponentsInChildren<Collider>(true))
        {
            if (collider.isTrigger || !collider.enabled)
                continue;
            if (collider is MeshCollider { convex: false })
            {
                collider.enabled = false;
                disabled.Add(collider);
            }
            else
            {
                collider.isTrigger = true;
                softened.Add(collider);
            }
        }
    }

    public bool Fits(Character character) => visuals && character.refs.backpackHandler.activeBackpackVisuals == visuals;

    /// <summary>Finds the handle: on top, on the side that goes against the wearer's back.</summary>
    private void Measure(Character character)
    {
        var bounds = new Bounds();
        bool any = false;
        // The meshes rather than the renderers, because the pack may be switched off right now.
        foreach (MeshFilter filter in visuals.view.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!filter.sharedMesh)
                continue;
            Bounds local = filter.sharedMesh.bounds;
            for (int corner = 0; corner < 8; corner++)
            {
                var sign = new Vector3((corner & 1) * 2 - 1, (corner & 2) - 1, (corner & 4) / 2 - 1);
                Vector3 point = model.InverseTransformPoint(filter.transform.TransformPoint(local.center + Vector3.Scale(local.extents, sign)));
                if (any)
                    bounds.Encapsulate(point);
                else
                    bounds = new Bounds(point, Vector3.zero);
                any = true;
            }
        }

        Vector3 head = character.GetBodypart(BodypartType.Head).transform.position;
        Vector3 hip = character.GetBodypart(BodypartType.Hip).transform.position;
        Vector3 torso = character.GetBodypart(BodypartType.Torso).transform.position;
        Vector3 up = NearestAxis(model.InverseTransformDirection(head - hip));
        Vector3 outward = model.InverseTransformDirection(model.TransformPoint(bounds.center) - torso);
        outward = NearestAxis(Vector3.ProjectOnPlane(outward, up));

        center = bounds.center;
        handle = bounds.center + Vector3.Scale(up, bounds.extents) * 0.95f - Vector3.Scale(outward, bounds.extents) * 0.6f;
        if (Handles.TryGetValue(visuals.backpackType, out Vector3 known))
        {
            handle = known;
            up = Vector3.up;
            outward = Vector3.back;
        }
        fix = Quaternion.Inverse(Quaternion.LookRotation(outward, up));
        Plugin.Log.LogDebug($"{visuals.backpackType}: size {bounds.size}, up {up}, outward {outward}, handle {handle}");
    }

    private static Vector3 NearestAxis(Vector3 v)
    {
        float x = Mathf.Abs(v.x), y = Mathf.Abs(v.y), z = Mathf.Abs(v.z);
        if (x >= y && x >= z)
            return Vector3.right * Mathf.Sign(v.x);
        return y >= z ? Vector3.up * Mathf.Sign(v.y) : Vector3.forward * Mathf.Sign(v.z);
    }

    /// <summary>Hangs the pack from a hand, swinging a little as the hand moves.</summary>
    /// <param name="grip">Forward is along the fingers, and up is out of the palm.</param>
    /// <param name="dt">0 to only catch up with the hand.</param>
    public void Place(Vector3 hand, Quaternion grip, float dt)
    {
        Vector3 fingers = grip * Vector3.forward;
        hand += grip * Vector3.up * (HandleDepth * model.lossyScale.y);
        if (!placed)
        {
            placed = true;
            weight = hand + Vector3.down * SwingLength;
            facing = fingers.Flat().sqrMagnitude > 0.01f ? fingers.Flat().normalized : Vector3.forward;
        }

        if (dt > 0f)
        {
            dt = Mathf.Min(dt, 0.05f);
            Vector3 before = weight;
            weightVelocity += Vector3.down * (Gravity * dt);
            weightVelocity *= Mathf.Exp(-SwingDamping * dt);
            weight += weightVelocity * dt;
            Vector3 rope = weight - hand;
            if (rope.sqrMagnitude > 4f)
                rope = Vector3.down; // Warped somewhere else.
            weight = hand + (rope.sqrMagnitude > 0.0001f ? rope.normalized : Vector3.down) * SwingLength;
            weightVelocity = Vector3.ClampMagnitude((weight - before) / dt, 6f);

            facing = Vector3.Slerp(facing, WantedFacing(grip, fingers), Utils.Smooth(9f, dt)).Flat().normalized;
            flight += dt / FlightTime;
        }

        // Half the swing, so it reads as heavy rather than as a toy on a string.
        Vector3 up = Vector3.Slerp(Vector3.up, (hand - weight).normalized, 0.5f);
        Quaternion rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(facing, up), up) * fix;
        Vector3 position = hand - rotation * Vector3.Scale(handle, model.lossyScale);
        if (flight < 1f)
        {
            Vector3 away = flightFrom - (position + rotation * Vector3.Scale(center, model.lossyScale));
            position += away * (1f - Utils.SmoothStep01(flight));
        }
        model.SetPositionAndRotation(position, rotation);
        PlaceContents();
    }

    /// <summary>
    /// A handle runs across the palm, so the pack turns until its handle does too. It could go either way round, so it
    /// goes with the fingers, or stays as it was when they point straight down at the end of a relaxed arm.
    /// </summary>
    private Vector3 WantedFacing(Quaternion grip, Vector3 fingers)
    {
        Vector3 flat = fingers.Flat();
        Vector3 across = (grip * Vector3.right).Flat();
        if (across.magnitude < 0.5f)
            return flat.magnitude > 0.35f ? flat.normalized : facing;
        Vector3 wanted = Vector3.Cross(across, Vector3.up).normalized;
        return Vector3.Dot(wanted, flat.magnitude > 0.35f ? flat : facing) < 0f ? -wanted : wanted;
    }

    /// <summary>PEAK has already put the contents where the pack was at the start of the frame.</summary>
    private void PlaceContents()
    {
        foreach (Item item in visuals.spawnedVisualItems.Values)
        {
            if (!item || item.itemState != ItemState.InBackpack || !item.backpackSlotTransform)
                continue;
            Quaternion rotation = item.backpackSlotTransform.rotation;
            item.transform.SetPositionAndRotation(item.backpackSlotTransform.position - rotation * item.centerOfMass * 0.5f, rotation);
        }
    }

    public void PutBack()
    {
        foreach (Collider collider in softened)
        {
            if (collider)
                collider.isTrigger = false;
        }
        foreach (Collider collider in disabled)
        {
            if (collider)
                collider.enabled = true;
        }
        if (!model)
            return;
        model.localPosition = homePosition;
        model.localRotation = homeRotation;
    }
}
