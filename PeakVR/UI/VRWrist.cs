using System.Collections.Generic;
using System.Linq;
using PeakVR.Game;
using PeakVR.XR;
using UnityEngine;

namespace PeakVR.UI;

/// <summary>
/// Wears PEAK's own stamina bar on the back of the off hand's wrist, like a watch. It's the game's real one, so injuries,
/// hunger, poison and the rest eat into it exactly as they do on a monitor. It only shows when the wrist is turned
/// towards the player. The item slots are on <see cref="VRBelt"/>.
/// </summary>
public static class VRWrist
{
    // Metres.
    private const float BarLength = 0.14f;
    private const float FromWrist = 0.06f;
    private const float AboveSkin = 0.035f;
    /// <summary>How many degrees it leans off the wrist to face the player's eyes.</summary>
    private const float MostTip = 45f;
    private const float LowStamina = 0.25f;
    private const float VeryLowStamina = 0.1f;

    private struct Moved
    {
        public Transform What;
        public Transform Parent;
        public int Index;
    }

    private static readonly List<Moved> Borrowed = new();
    private static readonly Vector3[] Corners = new Vector3[4];

    private static GUIManager owner;
    private static GUIManager refused;
    private static Canvas canvas;
    private static CanvasGroup group;
    private static float barUnits;
    private static float shown;
    private static bool turnedRound;
    private static float lastStamina = 1f;
    private static float nextWarning;

    private static int Hand => VRInput.Off.IsLeft ? 0 : 1;

    public static void Tick()
    {
        GUIManager gui = GUIManager.instance;
        if (owner && owner != gui)
            Clear();

        // While spectating it goes back on the panel, because it's showing someone else's stamina.
        bool wanted = gui && gui != refused && VRRig.InBody && VRSettings.WristHud && VRCanvases.Layer >= 0;
        if (wanted && !canvas)
            Attach(gui);
        else if (!wanted && canvas)
            GiveBack();

        WarnAboutStamina();
        if (!canvas)
            return;

        bool visible = Place(out float facing);
        float target = visible ? Mathf.InverseLerp(0.05f, 0.3f, facing) : 0f;
        shown = Mathf.MoveTowards(shown, target, Time.unscaledDeltaTime * 6f);
        group.alpha = shown * (gui.hudCanvasGroup ? gui.hudCanvasGroup.alpha : 1f);
        canvas.enabled = shown > 0.01f && gui.hudCanvas.enabled;
    }

    /// <param name="facing">1 when the player looks straight at it, 0 when they see it edge-on.</param>
    public static bool Place(out float facing)
    {
        facing = 0f;
        if (!canvas || !VRHands.TryGetForearm(Hand, out Vector3 elbow, out Vector3 wrist, out Vector3 back) || back.sqrMagnitude < 0.5f)
            return false;

        // Lined up with the forearm, so bending the wrist doesn't tip it, but turning the wrist does turn it.
        Vector3 along = (wrist - elbow).normalized;
        Vector3 position = wrist + (back * AboveSkin - along * FromWrist) * VRRig.Scale;
        Vector3 eyes = (VRRig.Head - position).normalized;
        facing = Vector3.Dot(back, eyes);
        Vector3 outward = Vector3.RotateTowards(back, eyes, MostTip * Mathf.Deg2Rad, 0f);

        // With an arm held across the chest, the left hand's fingers point right and the right hand's point left.
        Vector3 right = Vector3.ProjectOnPlane(Hand == 0 ? along : -along, outward);
        if (right.sqrMagnitude < 0.01f)
            return false;
        Vector3 up = Vector3.Cross(-outward, right.normalized);
        // With the arm the other way round it would be upside down, so it turns over like a phone's screen does.
        float upright = Vector3.Dot(up, VRRig.HeadRotation * Vector3.up);
        if (Mathf.Abs(upright) > 0.25f)
            turnedRound = upright < 0f;

        Transform face = canvas.transform;
        face.SetPositionAndRotation(position, Quaternion.LookRotation(-outward, turnedRound ? -up : up));
        face.localScale = Vector3.one * (BarLength * VRRig.Scale / barUnits);
        return true;
    }

    private static void Attach(GUIManager gui)
    {
        var bar = (RectTransform)gui.bar.transform;
        Transform[] slots = gui.items.Append(gui.backpack).Where(i => i).Select(i => i.transform).ToArray();
        // The injury, hunger and other segments sit beside the bar, so take whatever holds all of them.
        Transform stamina = CommonParent(gui.bar.transform.parent.GetComponentsInChildren<BarAffliction>(true).Select(a => a.transform).Append(bar).ToArray());
        if (gui.staminaCanvasGroup && stamina && stamina.IsChildOf(gui.staminaCanvasGroup.transform))
            stamina = gui.staminaCanvasGroup.transform;

        // Only take pieces that can come off on their own.
        bool alone = CanMove(gui, stamina) && !slots.Append(gui.interactName.transform).Append(gui.itemPromptMain.transform).Any(s => s.IsChildOf(stamina));
        if (!alone || gui.bar.fullBar.rect.width < 1f)
        {
            refused = gui;
            Plugin.Log.LogWarning("PEAK's stamina bar isn't laid out the way PeakVR expects, so it stays on the floating panel.");
            return;
        }

        owner = gui;
        var host = new GameObject("PeakVR Wrist") { layer = VRCanvases.Layer };
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(host, gui.gameObject.scene);
        canvas = host.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = VRPointer.Eye;
        group = host.AddComponent<CanvasGroup>();
        group.blocksRaycasts = group.interactable = false;
        ((RectTransform)host.transform).sizeDelta = Vector2.one;
        shown = 0f;

        RectTransform top = Borrow(stamina);
        // This takes the bar's place during some mushroom trips.
        if (gui.mushroomsCanvasGroup && gui.mushroomsCanvasGroup.transform.parent == Borrowed[0].Parent)
            Borrow(gui.mushroomsCanvasGroup.transform, top);
        Rect barRect = Measure(top, new Transform[] { gui.bar.fullBar });
        barUnits = barRect.width;
        top.localPosition = -barRect.center;

        foreach (Transform child in host.GetComponentsInChildren<Transform>(true))
            child.gameObject.layer = VRCanvases.Layer;
    }

    private static bool CanMove(GUIManager gui, Transform piece) =>
        piece && piece is RectTransform && piece.parent is RectTransform && piece != gui.hudCanvas.transform && !piece.GetComponent<Canvas>();

    /// <summary>Moves a piece of PEAK's HUD onto the wrist, inside a stand-in for its old parent so its layout stays the same.</summary>
    private static RectTransform Borrow(Transform what, RectTransform holder = null)
    {
        var parent = (RectTransform)what.parent;
        if (!holder)
        {
            holder = new GameObject(what.name, typeof(RectTransform)).GetComponent<RectTransform>();
            holder.SetParent(canvas.transform, false);
            holder.anchorMin = holder.anchorMax = Vector2.one * 0.5f;
            holder.pivot = parent.pivot;
            holder.sizeDelta = parent.rect.size;
        }
        Borrowed.Add(new Moved { What = what, Parent = parent, Index = what.GetSiblingIndex() });
        what.SetParent(holder, false);
        return holder;
    }

    private static Rect Measure(RectTransform holder, IEnumerable<Transform> pieces)
    {
        Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
        foreach (RectTransform piece in pieces.OfType<RectTransform>())
        {
            piece.GetWorldCorners(Corners);
            foreach (Vector3 corner in Corners)
            {
                Vector2 local = holder.InverseTransformPoint(corner);
                min = Vector2.Min(min, local);
                max = Vector2.Max(max, local);
            }
        }
        return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
    }

    internal static Transform CommonParent(IReadOnlyList<Transform> pieces)
    {
        Transform parent = pieces.Count > 0 ? pieces[0].parent : null;
        while (parent && !pieces.All(p => p.IsChildOf(parent)))
            parent = parent.parent;
        return parent;
    }

    private static void GiveBack()
    {
        // Last out, first back, so everything lands in its old order.
        for (int i = Borrowed.Count - 1; i >= 0; i--)
        {
            Moved piece = Borrowed[i];
            if (!piece.What || !piece.Parent)
                continue;
            piece.What.SetParent(piece.Parent, false);
            piece.What.SetSiblingIndex(piece.Index);
        }
        Clear();
    }

    private static void Clear()
    {
        Borrowed.Clear();
        if (canvas)
            Object.Destroy(canvas.gameObject);
        canvas = null;
        owner = null;
    }

    /// <summary>Nobody checks their wrist in the middle of a hard move, so the hand buzzes when stamina gets low.</summary>
    private static void WarnAboutStamina()
    {
        Character character = Character.localCharacter;
        if (!VRRig.InBody || !character || character.data.passedOut)
        {
            lastStamina = 1f;
            return;
        }

        float stamina = character.data.currentStamina + character.data.extraStamina;
        bool dropping = stamina < lastStamina - 0.00001f;
        bool crossed = lastStamina >= LowStamina && stamina < LowStamina;
        lastStamina = stamina;
        if (!dropping || stamina <= 0.005f || (!crossed && (stamina > VeryLowStamina || Time.time < nextWarning)))
            return;
        nextWarning = Time.time + 0.8f;
        Haptics.Pulse(VRInput.Off, stamina < VeryLowStamina ? 0.7f : 0.45f, 0.12f);
    }
}
