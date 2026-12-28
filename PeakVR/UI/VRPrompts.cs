using System.Collections.Generic;
using System.Linq;
using PeakVR.Game;
using UnityEngine;

namespace PeakVR.UI;

/// <summary>
/// Leaves out PEAK's button hints, which are about a keyboard or gamepad the player isn't holding. Things to pick up
/// glow instead. For everything else, its name floats beside it.
/// </summary>
public static class VRPrompts
{
    private const float Above = 0.14f;

    private static readonly List<CanvasGroup> Hints = new();
    private static GUIManager owner;
    private static CanvasGroup label;
    /// <summary>Which ascent this is, or that it's a custom run. PEAK keeps it in a corner of the screen.</summary>
    private static CanvasGroup ascent;
    private static Vector3 labelCenter;

    public static void Tick()
    {
        GUIManager gui = GUIManager.instance;
        if (!gui)
            return;
        if (gui != owner)
            Find(gui);

        foreach (CanvasGroup hint in Hints)
        {
            if (hint)
                hint.alpha = 0f;
        }
        // There are no corners in a headset, so it would hang in the air. The pause menu is the place for it.
        if (ascent)
            ascent.alpha = VRCanvases.MenuOpen ? 1f : 0f;
        if (!label || !VRRig.InBody || VRCanvases.MenuOpen || VRCanvases.WheelOpen)
            return;

        IInteractible target = gui.currentInteractable;
        bool named = target is Object thing && thing && target is not (Item or FakeItem or BackpackOnBackVisuals);
        label.alpha = named ? 1f : 0f;
        if (named)
            VRCanvases.PinToWorld(label.transform, target.Center() + Vector3.up * (Above * VRRig.Scale), labelCenter);
    }

    private static void Find(GUIManager gui)
    {
        owner = gui;
        Hints.Clear();
        label = null;
        var badge = Object.FindAnyObjectByType<AscentUI>(FindObjectsInactive.Include);
        ascent = badge && badge.text ? Fade(badge.text.transform) : null;
        if (gui.interactName)
        {
            label = Fade(gui.interactName.transform);
            labelCenter = ((RectTransform)label.transform).rect.center;
        }

        Transform[] interact = { Of(gui.interactPromptPrimary), Of(gui.interactPromptSecondary), Of(gui.interactPromptHold), Of(gui.interactPromptLunge) };
        Transform[] item = new Component[] { gui.itemPromptMain, gui.itemPromptSecondary, gui.itemPromptScroll, gui.itemPromptDrop, gui.itemPromptThrow }
            .Select(c => c ? c.transform : null).ToArray();
        Hide(gui, interact);
        Hide(gui, item);
        Hide(gui, Of(gui.spectatingInputs));
        Hide(gui, HelperFunctions.FindChildRecursive("ControllerPrompts", gui.transform));
        Hide(gui, HelperFunctions.FindChildRecursive("Controller-Prompts", gui.transform));
    }

    private static Transform Of(GameObject thing) => thing ? thing.transform : null;

    /// <summary>Hides whatever holds all of these together, or each of them if that would hide something else too.</summary>
    private static void Hide(GUIManager gui, params Transform[] pieces)
    {
        pieces = pieces.Where(p => p).ToArray();
        if (pieces.Length == 0)
            return;
        Transform group = pieces.Length == 1 ? pieces[0] : VRWrist.CommonParent(pieces);
        bool alone = group && !group.GetComponent<Canvas>() && !group.GetComponentInChildren<InventoryItemUI>(true)
                     && !group.GetComponentInChildren<StaminaBar>(true) && !(gui.interactName && gui.interactName.transform.IsChildOf(group));
        foreach (Transform piece in alone ? new[] { group } : pieces)
            Hints.Add(Fade(piece));
    }

    private static CanvasGroup Fade(Transform piece) => piece.TryGetComponent(out CanvasGroup fade) ? fade : piece.gameObject.AddComponent<CanvasGroup>();
}
