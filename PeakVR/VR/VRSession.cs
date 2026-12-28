using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;

namespace PeakVR.XR;

/// <summary>Starts OpenXR and owns the headset session.</summary>
public static class VRSession
{
    // Looked up by name because the profiles are stripped down differently between plugin versions.
    private static readonly string[] InteractionProfiles =
    {
        "OculusTouchControllerProfile",
        "ValveIndexControllerProfile",
        "HTCViveControllerProfile",
        "MicrosoftMotionControllerProfile",
        "HPReverbG2ControllerProfile",
        "KHRSimpleControllerProfile"
    };

    private static readonly List<XRDisplaySubsystem> Displays = new();
    private static readonly List<XRInputSubsystem> Inputs = new();
    private static XRManagerSettings manager;

    /// <summary>True while the headset is showing the game.</summary>
    public static bool Running { get; private set; }

    /// <summary>Raised when the player recentres from the headset's own menu.</summary>
    public static event Action Recentered;

    public static bool Start()
    {
        if (manager != null)
            return true;

        try
        {
            ConfigureOpenXR();

            var general = ScriptableObject.CreateInstance<XRGeneralSettings>();
            manager = ScriptableObject.CreateInstance<XRManagerSettings>();
            general.hideFlags = manager.hideFlags = HideFlags.HideAndDontSave;
            general.Manager = manager;
            HarmonyLib.AccessTools.Field(typeof(XRGeneralSettings), "s_RuntimeSettingsInstance").SetValue(null, general);

            var loader = ScriptableObject.CreateInstance<OpenXRLoader>();
            loader.hideFlags = HideFlags.HideAndDontSave;
#pragma warning disable CS0618 // the replacement needs editor-time registration
            manager.loaders.Add(loader);
#pragma warning restore CS0618
            manager.InitializeLoaderSync();

            if (manager.activeLoader == null)
            {
                Plugin.Log.LogWarning("No VR headset or OpenXR runtime answered, so PEAK stays on the monitor.");
                manager = null;
                return false;
            }

            manager.StartSubsystems();
            Plugin.Log.LogInfo($"OpenXR started: {OpenXRRuntime.name} {OpenXRRuntime.version} on {SystemInfo.graphicsDeviceType}");
            return true;
        }
        catch (Exception e)
        {
            Plugin.Log.LogError($"Starting VR failed, so PEAK stays on the monitor: {e}");
            manager = null;
            return false;
        }
    }

    public static void Stop()
    {
        if (manager == null)
            return;

        Running = false;
        manager.StopSubsystems();
        manager.DeinitializeLoader();
        manager = null;
    }

    /// <summary>Refreshes <see cref="Running"/> and applies per-session options. Call once a frame.</summary>
    public static void Update()
    {
        SubsystemManager.GetSubsystems(Displays);
        bool running = manager != null && Displays.Any(d => d.running);
        if (running && !Running)
            OnStarted();

        Running = running;
        if (!running)
            return;

        // The headset paces the frames; the monitor's refresh rate must not.
        if (QualitySettings.vSyncCount != 0)
            QualitySettings.vSyncCount = 0;
        if (Application.targetFrameRate > 0)
            Application.targetFrameRate = -1;

        // Headsets describe the corners of the picture nobody can see, and Unity blacks them out to save time. PEAK
        // shipped without the shader for that, so instead the shape turns up in the world as a broken blob.
        if (XRSRPSettings.useVisibilityMesh || XRSRPSettings.occlusionMeshScale != 0f || XRSettings.useOcclusionMesh)
        {
            XRSRPSettings.useVisibilityMesh = false;
            XRSRPSettings.occlusionMeshScale = 0f;
            XRSettings.useOcclusionMesh = false;
        }

        float scale = VRSettings.RenderScale.Value;
        if (Mathf.Abs(XRSettings.eyeTextureResolutionScale - scale) > 0.01f)
            XRSettings.eyeTextureResolutionScale = scale;
    }

    private static void OnStarted()
    {
        SubsystemManager.GetSubsystems(Inputs);
        foreach (XRInputSubsystem input in Inputs)
        {
            if (!input.TrySetTrackingOriginMode(TrackingOriginModeFlags.Floor))
                Plugin.Log.LogWarning("The headset has no floor level, so height is estimated instead.");
            input.trackingOriginUpdated -= OnTrackingOriginUpdated;
            input.trackingOriginUpdated += OnTrackingOriginUpdated;
        }
    }

    private static void OnTrackingOriginUpdated(XRInputSubsystem _) => Recentered?.Invoke();

    private static void ConfigureOpenXR()
    {
        OpenXRSettings settings = OpenXRSettings.Instance;
        settings.hideFlags = HideFlags.HideAndDontSave;
        // PEAK's shaders were compiled without single-pass stereo, so each eye gets its own pass.
        settings.renderMode = OpenXRSettings.RenderMode.MultiPass;

        var features = new List<OpenXRFeature>();
        Type[] types = typeof(OpenXRSettings).Assembly.GetTypes();
        foreach (string name in InteractionProfiles)
        {
            Type type = types.FirstOrDefault(t => t.Name == name && typeof(OpenXRFeature).IsAssignableFrom(t));
            if (type == null)
                continue;

            var feature = (OpenXRFeature)ScriptableObject.CreateInstance(type);
            feature.hideFlags = HideFlags.HideAndDontSave;
            feature.enabled = true;
            features.Add(feature);
        }

        HarmonyLib.AccessTools.Field(typeof(OpenXRSettings), "features").SetValue(settings, features.ToArray());
    }
}
