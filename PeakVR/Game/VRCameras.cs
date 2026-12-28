using System;
using PeakVR.UI;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace PeakVR.Game;

/// <summary>
/// Covers the times PEAK isn't using its gameplay camera: the title screen, cutscenes and loading. The scene's own
/// camera is left where it is, and the headset looks out from the same spot.
/// </summary>
public static class VRCameras
{
    /// <summary>A bigger change than this is a cut to a new shot. Smaller ones are pans, which would spin the player.</summary>
    private const float CutAngle = 30f;

    private static Camera headset;
    private static Camera shown;
    private static bool active;
    private static int shownMask;
    private static float heading;

    /// <summary>Runs after PEAK's cameras. Does nothing if the gameplay camera already posed the headset this frame.</summary>
    public static void Tick()
    {
        if (VRRig.PosedThisFrame)
        {
            Release();
            return;
        }

        MainCamera main = MainCamera.instance;
        if (main && main.isActiveAndEnabled && main.cam && main.cam.enabled && main.GetComponent<MainCameraMovement>())
        {
            // The level is ready but the player hasn't spawned into it yet.
            Release();
            VRRig.Attach(main.cam);
            VRRig.FollowPose(VRRig.StartPosition, VRRig.StartHeading, spectating: false);
            return;
        }

        Show(FindSceneCamera());
    }

    private static Camera FindSceneCamera()
    {
        Camera best = null;
        foreach (Camera camera in Camera.allCameras)
        {
            if (camera == headset || camera.targetTexture || !camera.enabled
                || camera.GetUniversalAdditionalCameraData().renderType != CameraRenderType.Base)
                continue;
            if (!best || camera.depth > best.depth)
                best = camera;
        }
        return best;
    }

    private static void Show(Camera scene)
    {
        bool changed = !active || scene != shown;
        if (changed)
        {
            Release();
            active = true;
            shown = scene;
            CopyLook(scene);
            headset.enabled = true;
            VRRig.Attach(headset);
            VRCanvases.AttachTo(headset);
            VRRig.ResetPoseAnchor();
            if (scene)
                heading = scene.transform.eulerAngles.y;
        }

        if (!scene)
        {
            // Between scenes there's no world to draw, only the loading screen.
            VRRig.FollowPose(Vector3.zero, 0f, spectating: false, followHeading: false);
            return;
        }

        float current = scene.transform.eulerAngles.y;
        if (Mathf.Abs(Mathf.DeltaAngle(heading, current)) > CutAngle)
        {
            heading = current;
            VRRig.ResetPoseAnchor();
        }
        VRRig.FollowPose(scene.transform.position, heading, spectating: false);
    }

    private static void CopyLook(Camera scene)
    {
        if (!headset)
        {
            var host = new GameObject("PeakVR Camera");
            UnityEngine.Object.DontDestroyOnLoad(host);
            headset = host.AddComponent<Camera>();
        }

        UniversalAdditionalCameraData data = headset.GetUniversalAdditionalCameraData();
        if (!scene)
        {
            headset.cullingMask = 0;
            headset.clearFlags = CameraClearFlags.SolidColor;
            headset.backgroundColor = Color.black;
            data.renderPostProcessing = false;
            return;
        }

        headset.CopyFrom(scene);
        headset.depth = scene.depth + 1f;
        CopyRenderSettings(scene, data);

        shownMask = scene.cullingMask;
        scene.cullingMask = 0;
        scene.GetUniversalAdditionalCameraData().allowXRRendering = false;
    }

    public static void CopyRenderSettings(Camera from, UniversalAdditionalCameraData to)
    {
        UniversalAdditionalCameraData source = from.GetUniversalAdditionalCameraData();
        to.renderPostProcessing = source.renderPostProcessing;
        to.antialiasing = source.antialiasing;
        to.antialiasingQuality = source.antialiasingQuality;
        to.volumeLayerMask = source.volumeLayerMask;
        to.renderShadows = source.renderShadows;
        to.requiresColorOption = source.requiresColorOption;
        to.requiresDepthOption = source.requiresDepthOption;
        if (HarmonyLib.AccessTools.Field(typeof(UniversalAdditionalCameraData), "m_RendererIndex")?.GetValue(source) is int renderer and >= 0)
            to.SetRenderer(renderer);
    }

    private static void Release()
    {
        if (!active)
            return;
        active = false;
        if (shown)
        {
            shown.cullingMask = shownMask;
            shown.GetUniversalAdditionalCameraData().allowXRRendering = true;
        }
        shown = null;
        if (headset)
            headset.enabled = false;
    }
}
