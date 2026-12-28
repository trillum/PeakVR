using System.Collections.Generic;
using PeakVR.Game;
using PeakVR.XR;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace PeakVR.UI;

/// <summary>Moves PEAK's screen UI onto a panel floating in front of the player.</summary>
public static class VRCanvases
{
    private const float PanelWidthDegrees = 60f;
    private const float ScanInterval = 0.5f;
    /// <summary>The share of the screen that something has to cover to count as a backdrop. Scaled canvases are smaller than it.</summary>
    private const float CoversAll = 0.6f;
    private static readonly Vector2 VirtualScreen = new(1920f, 1080f);

    private static readonly List<Canvas> Panels = new();
    private static readonly Dictionary<Transform, (Vector3 Place, Vector3 Center)> Tags = new();
    private static readonly List<Transform> GoneTags = new();
    private static Camera overlay;
    private static int layer = -1;
    private static float nextScan;
    private static Vector3 panelPosition;
    private static Quaternion panelRotation = Quaternion.identity;
    private static bool menuWasOpen;
    private static bool placed;

    public static Camera Overlay => overlay;
    public static int Layer => layer;
    public static IReadOnlyList<Canvas> All => Panels;

    /// <summary>Which way the panels face in the world.</summary>
    public static Quaternion Facing => VRRig.ToWorld(panelRotation);

    public static bool WheelOpen => GUIManager.instance && GUIManager.instance.wheelActive;

    public static bool MenuOpen
    {
        get
        {
            if (!Character.localCharacter || GUIManager.InPauseMenu)
                return true;
            foreach (MenuWindow window in MenuWindow.AllActiveWindows)
            {
                if (window && window.showCursorWhileOpen)
                    return true;
            }
            return false;
        }
    }

    /// <summary>Draws the panels after the world, so walls never cover them.</summary>
    public static void AttachTo(Camera camera)
    {
        if (layer < 0)
            layer = FindFreeLayer();
        if (overlay == null)
        {
            overlay = new GameObject("PeakVR UI Camera").AddComponent<Camera>();
            overlay.GetUniversalAdditionalCameraData().renderType = CameraRenderType.Overlay;
        }

        AllowLayer();
        overlay.transform.SetParent(camera.transform, false);
        overlay.cullingMask = 1 << layer;
        overlay.nearClipPlane = camera.nearClipPlane;
        overlay.farClipPlane = camera.farClipPlane;
        camera.cullingMask &= ~(1 << layer);
        List<Camera> stack = camera.GetUniversalAdditionalCameraData().cameraStack;
        if (stack != null && !stack.Contains(overlay))
            stack.Add(overlay);
        nextScan = 0f;
        placed = false;
    }

    /// <summary>PEAK's renderers only draw the layers they've been told about, and ours isn't one the game knows.</summary>
    private static void AllowLayer()
    {
        if (GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset pipeline)
            return;
        foreach (ScriptableRendererData data in pipeline.rendererDataList)
        {
            if (data is not UniversalRendererData renderer || (renderer.transparentLayerMask.value & (1 << layer)) != 0)
                continue;
            renderer.opaqueLayerMask |= 1 << layer;
            renderer.transparentLayerMask |= 1 << layer;
        }
    }

    /// <summary>
    /// PEAK darkens the whole screen behind its menus. On a panel with edges that's a big black sheet hanging in front of
    /// the world, so it isn't drawn. It still catches clicks, which keeps them off whatever is behind the menu.
    /// </summary>
    public static void HideShading(Transform root)
    {
        foreach (Graphic graphic in root.GetComponentsInChildren<Graphic>(true))
        {
            if (IsShading(graphic) && !graphic.GetComponent<Undrawn>())
                graphic.gameObject.AddComponent<Undrawn>();
        }
    }

    private static bool IsShading(Graphic graphic)
    {
        if (graphic is not (Image or RawImage) || graphic.GetComponent<Selectable>() || graphic.GetComponentInParent<LoadingScreen>(true)
            || graphic.GetComponentInParent<Transition>(true))
            return false;
        if (graphic.name.Trim() is "Vignette" or "Darken")
            return true;

        // A picture keeps its own colours, so only something with nothing on it can be told to be plain black.
        bool plain = graphic is Image image ? !image.sprite || image.sprite.texture.width <= 16 : !((RawImage)graphic).texture;
        if (!plain || graphic.color.maxColorComponent > 0.25f)
            return false;
        Vector2 size = graphic.rectTransform.rect.size;
        return size.x >= VirtualScreen.x * CoversAll && size.y >= VirtualScreen.y * CoversAll;
    }

    /// <summary>Takes part in everything except being drawn.</summary>
    private sealed class Undrawn : BaseMeshEffect
    {
        public override void ModifyMesh(VertexHelper mesh) => mesh.Clear();
    }

    public static void Tick()
    {
        if (layer < 0 || VRRig.Root == null)
            return;
        if (Time.unscaledTime >= nextScan)
        {
            nextScan = Time.unscaledTime + ScanInterval;
            Scan();
        }
        FollowHead();
        Place();
        PlaceTags();
    }

    /// <summary>Picks up new canvases this frame rather than at the next scan, for things that open instantly.</summary>
    public static void ScanSoon() => nextScan = 0f;

    /// <summary>Floats a piece of the HUD at a real place in the world instead of a spot on the screen.</summary>
    /// <param name="center">Which point of the piece should land there, in its own space.</param>
    public static void PinToWorld(Transform tag, Vector3 position, Vector3 center = default) => Tags[tag] = (position, center);

    private static void PlaceTags()
    {
        GoneTags.Clear();
        float panelDistance = VRSettings.HudDistance.Value * VRRig.Scale;
        foreach (KeyValuePair<Transform, (Vector3 Place, Vector3 Center)> pair in Tags)
        {
            Transform tag = pair.Key;
            if (!tag)
            {
                GoneTags.Add(tag);
                continue;
            }
            Vector3 away = pair.Value.Place - VRRig.Head;
            if (away.sqrMagnitude < 0.01f)
                continue;
            // Far names stay readable, and near ones don't fill the view.
            tag.localScale = Vector3.one * Mathf.Clamp(away.magnitude / panelDistance, 0.2f, 8f);
            tag.SetPositionAndRotation(pair.Value.Place, Quaternion.LookRotation(away));
            tag.position -= tag.TransformVector(pair.Value.Center);
        }
        foreach (Transform tag in GoneTags)
            Tags.Remove(tag);
    }

    private static void Scan()
    {
        Panels.RemoveAll(c => c == null);
        foreach (Canvas canvas in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Canvas root = FindRoot(canvas);
            if (root == canvas)
            {
                if (!Panels.Contains(canvas) && IsScreenUI(canvas))
                    Convert(canvas);
            }
            else if (canvas.gameObject.layer != layer && Panels.Contains(root))
            {
                canvas.gameObject.layer = layer;
            }
        }
    }

    // Unity only keeps isRootCanvas right for active canvases, and most of PEAK's menus start out inactive.
    private static Canvas FindRoot(Canvas canvas)
    {
        Canvas root = canvas;
        for (Transform t = canvas.transform.parent; t; t = t.parent)
        {
            if (t.TryGetComponent(out Canvas above))
                root = above;
        }
        return root;
    }

    // A canvas on some other camera is being drawn into a texture, which works the same in VR.
    private static bool IsScreenUI(Canvas canvas) =>
        canvas.renderMode == RenderMode.ScreenSpaceOverlay
        || (canvas.renderMode == RenderMode.ScreenSpaceCamera && (!canvas.worldCamera || !canvas.worldCamera.targetTexture)
            && !(GUIManager.instance && canvas.worldCamera && canvas.worldCamera == GUIManager.instance.heroCamera));

    private static void Convert(Canvas canvas)
    {
        float scale = 1f;
        if (canvas.TryGetComponent(out CanvasScaler scaler))
        {
            Vector2 ratio = VirtualScreen / scaler.referenceResolution;
            scale = scaler.uiScaleMode != CanvasScaler.ScaleMode.ScaleWithScreenSize ? scaler.scaleFactor
                : scaler.screenMatchMode switch
                {
                    CanvasScaler.ScreenMatchMode.Expand => Mathf.Min(ratio.x, ratio.y),
                    CanvasScaler.ScreenMatchMode.Shrink => Mathf.Max(ratio.x, ratio.y),
                    _ => Mathf.Pow(2f, Mathf.Lerp(Mathf.Log(ratio.x, 2f), Mathf.Log(ratio.y, 2f), scaler.matchWidthOrHeight))
                };
        }

        canvas.renderMode = RenderMode.WorldSpace;
        var rect = (RectTransform)canvas.transform;
        rect.sizeDelta = VirtualScreen / Mathf.Max(scale, 0.01f);
        // Unity only centres screen canvases once they've been shown, and menus start out hidden.
        rect.pivot = Vector2.one * 0.5f;
        foreach (Transform child in canvas.GetComponentsInChildren<Transform>(true))
            child.gameObject.layer = layer;
        canvas.worldCamera = VRPointer.Eye;
        HideShading(canvas.transform);
        Panels.Add(canvas);
    }

    /// <summary>The HUD drifts after the head. Menus stay put so they can be read and pointed at.</summary>
    private static void FollowHead()
    {
        Vector3 forward = VRInput.HeadRotation * Vector3.forward;
        bool frozen = MenuOpen && menuWasOpen && placed && Vector3.Angle(panelRotation * Vector3.forward, forward) < 75f;
        if (!frozen)
        {
            Vector3 facing = MenuOpen ? forward.Flat() : forward;
            if (facing.sqrMagnitude > 0.01f)
            {
                Quaternion target = Quaternion.LookRotation(facing);
                panelRotation = placed && !MenuOpen ? Quaternion.Slerp(panelRotation, target, Utils.Smooth(6f, Time.unscaledDeltaTime)) : target;
            }
            panelPosition = VRInput.HeadPosition + panelRotation * Vector3.forward * VRSettings.HudDistance.Value;
            placed = VRInput.HeadTracked;
        }
        menuWasOpen = MenuOpen;
    }

    private static void Place()
    {
        float width = 2f * VRSettings.HudDistance.Value * Mathf.Tan(PanelWidthDegrees * 0.5f * Mathf.Deg2Rad) * VRSettings.HudSize.Value;
        Vector3 position = VRRig.ToWorld(panelPosition);
        Quaternion rotation = VRRig.ToWorld(panelRotation);
        foreach (Canvas canvas in Panels)
        {
            if (!canvas)
                continue;
            var rect = (RectTransform)canvas.transform;
            float parent = rect.parent ? Mathf.Max(rect.parent.lossyScale.x, 0.0001f) : 1f;
            rect.SetPositionAndRotation(position, rotation);
            rect.localScale = Vector3.one * (width * VRRig.Scale / Mathf.Max(rect.sizeDelta.x, 1f) / parent);
        }
    }

    private static int FindFreeLayer()
    {
        for (int i = 31; i > 7; i--)
        {
            if (string.IsNullOrEmpty(LayerMask.LayerToName(i)))
                return i;
        }
        return 5;
    }
}
