using PeakVR.Game;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PeakVR.UI;

/// <summary>
/// A headset can't change its field of view, so binoculars show a zoomed picture in front of the player instead. PEAK's
/// own binocular mask is drawn on that picture only; over the whole headset view it would be a second pair of holes.
/// </summary>
public static class VRBinoculars
{
    private const int PictureWidth = 1440;
    private const int PictureHeight = 810;
    /// <summary>Half the height of the picture as the player sees it, in degrees.</summary>
    private const float HalfHeight = 21f;
    /// <summary>Half of PEAK's usual field of view, which its zoom levels are meant to be seen against.</summary>
    private const float HalfMonitorView = 35f;
    private const float Distance = 1.5f;
    private const float Steadiness = 14f;

    private static Camera camera;
    private static MeshRenderer lens;
    private static RenderTexture picture;
    private static ScriptableRendererFeature mask;
    private static int lastFrame = -1;
    private static float fov = 20f;

    public static bool Active => lastFrame >= Time.frameCount - 1;

    public static bool IsLens(Camera other) => camera && other == camera;

    /// <summary>Call every frame the binoculars are up.</summary>
    public static void Show(float fieldOfView)
    {
        lastFrame = Time.frameCount;
        fov = fieldOfView;
    }

    public static void Tick()
    {
        bool show = Active && VRRig.Camera && VRCanvases.Overlay;
        if (show && !lens)
            CreateLens();
        if (lens)
            VRShapes.Tint(lens, show ? Color.white : Color.clear);

        if (!show)
        {
            Close();
            return;
        }

        if (GUIManager.instance && GUIManager.instance.binocularOverlay)
            GUIManager.instance.binocularOverlay.enabled = false;

        Quaternion look = VRRig.Camera.transform.rotation;
        if (camera)
            // Zooming in magnifies every small shake of the head as well.
            look = Quaternion.Slerp(camera.transform.rotation, look, Utils.Smooth(Steadiness, Time.unscaledDeltaTime));
        else
            Open();
        camera.transform.SetPositionAndRotation(VRRig.Camera.transform.position, look);
        camera.fieldOfView = Zoomed(fov);
    }

    /// <summary>Things should look as much bigger as they do on a monitor, though the picture covers less of the view.</summary>
    private static float Zoomed(float monitorFov)
    {
        float size = Mathf.Tan(HalfHeight * Mathf.Deg2Rad) / Mathf.Tan(HalfMonitorView * Mathf.Deg2Rad);
        return 2f * Mathf.Rad2Deg * Mathf.Atan(Mathf.Tan(monitorFov * 0.5f * Mathf.Deg2Rad) * size);
    }

    private static void CreateLens()
    {
        lens = VRShapes.Create("Binoculars", VRShapes.Rectangle(), VRCanvases.Overlay.transform, VRCanvases.Layer, -900);
        float height = Distance * Mathf.Tan(HalfHeight * Mathf.Deg2Rad);
        lens.transform.localPosition = Vector3.forward * Distance;
        lens.transform.localScale = new Vector3(height * PictureWidth / PictureHeight, height, 1f);
    }

    private static void Open()
    {
        picture = new RenderTexture(PictureWidth, PictureHeight, 24, GraphicsFormat.R8G8B8A8_SRGB) { name = "PeakVR Binoculars" };
        camera = new GameObject("PeakVR Binoculars Camera").AddComponent<Camera>();
        camera.CopyFrom(VRRig.Camera);
        camera.targetTexture = picture;
        camera.depth = VRRig.Camera.depth - 10f;
        camera.stereoTargetEye = StereoTargetEyeMask.None;
        UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
        VRCameras.CopyRenderSettings(VRRig.Camera, data);
        data.allowXRRendering = false;
        camera.aspect = (float)PictureWidth / PictureHeight;
        lens.sharedMaterial.mainTexture = picture;

        Item item = Character.localCharacter ? Character.localCharacter.data.currentItem : null;
        if (item && item.TryGetComponent(out Action_ShowBinocularOverlay binoculars) && binoculars.featureManager)
            mask = binoculars.featureManager.rendererFeature;
        RenderPipelineManager.beginCameraRendering += MaskOnlyPicture;
    }

    private static void Close()
    {
        if (picture)
        {
            RenderPipelineManager.beginCameraRendering -= MaskOnlyPicture;
            if (mask)
                mask.SetActive(false);
            mask = null;
            picture.Release();
            Object.Destroy(picture);
            picture = null;
        }
        if (camera)
            Object.Destroy(camera.gameObject);
        camera = null;
    }

    private static void MaskOnlyPicture(ScriptableRenderContext _, Camera rendering)
    {
        if (mask)
            mask.SetActive(rendering == camera);
    }
}
