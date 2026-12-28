using System.Collections.Generic;
using PeakVR.Game;
using UnityEngine;

namespace PeakVR.UI;

/// <summary>
/// See-through boxes that show where things go in a backpack. The one an item is inside of turns yellow, and letting go
/// leaves it there.
/// </summary>
public static class VRPackSlots
{
    /// <summary>In metres. PEAK's slots are 24 cm apart at their closest.</summary>
    private const float BoxSize = 0.19f;
    private const float Fade = 8f;

    private static readonly Color Free = new(0.93f, 0.91f, 0.82f, 0.3f);
    private static readonly Color Chosen = new(1f, 0.8f, 0.1f, 0.6f);
    /// <summary>With nothing to put in, the boxes only hint that there's room.</summary>
    private const float EmptyHanded = 0.4f;

    private sealed class Box
    {
        public MeshRenderer Renderer;
        public Transform Slot;
        public float Shown, Hover;
        public bool Wanted, Hovered;
    }

    private static readonly List<Box> Boxes = new();
    private static Mesh mesh;

    /// <summary>Asks for a box around this slot for the current frame.</summary>
    public static void Show(Transform slot, bool hovered)
    {
        Box box = Boxes.Find(b => b.Slot == slot) ?? Boxes.Find(b => !b.Slot || b.Shown <= 0f);
        if (box == null)
        {
            mesh ??= VRShapes.Box();
            box = new Box { Renderer = VRShapes.Create("PeakVR Backpack Slot", mesh, null, 0, 0) };
            Object.DontDestroyOnLoad(box.Renderer.gameObject);
            Boxes.Add(box);
        }
        if (box.Slot != slot)
            box.Shown = box.Hover = 0f;
        box.Slot = slot;
        box.Wanted = true;
        box.Hovered = hovered;
    }

    public static void Tick(bool holdingItem)
    {
        float dt = Time.unscaledDeltaTime;
        foreach (Box box in Boxes)
        {
            box.Shown = Mathf.MoveTowards(box.Shown, !box.Wanted ? 0f : holdingItem ? 1f : EmptyHanded, dt * Fade);
            box.Hover = Mathf.MoveTowards(box.Hover, box.Wanted && box.Hovered ? 1f : 0f, dt * Fade);
            box.Wanted = box.Hovered = false;
            Color color = Color.Lerp(Free, Chosen, box.Hover);
            color.a *= box.Slot ? box.Shown : 0f;
            VRShapes.Tint(box.Renderer, color);
        }
        Place();
    }

    /// <summary>Keeps the boxes on a backpack that's being carried.</summary>
    public static void Place()
    {
        foreach (Box box in Boxes)
        {
            if (!box.Slot || !box.Renderer.enabled)
                continue;
            // The slots themselves are turned every which way, to make things look stuffed in. The boxes sit straight.
            Transform pack = box.Slot.GetComponentInParent<BackpackVisuals>() is { } visuals ? visuals.transform : box.Slot;
            Transform shape = box.Renderer.transform;
            shape.SetPositionAndRotation(box.Slot.position, pack.rotation);
            shape.localScale = Vector3.one * (BoxSize * VRRig.Scale * 0.5f * (1f + 0.08f * box.Hover));
        }
    }
}
