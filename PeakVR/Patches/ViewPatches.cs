using UnityEngine.XR;
using UnityEngine.Rendering;
using System.Reflection;
using HarmonyLib;
using PeakVR.Game;
using PeakVR.UI;
using PeakVR.XR;
using TMPro;
using UnityEngine;

namespace PeakVR.Patches;

[HarmonyPatch(typeof(LoadingScreen), nameof(LoadingScreen.Awake))]
internal static class LoadingScreenPatch
{
    private static void Postfix(LoadingScreen __instance)
    {
        VRScreenEffects.Loading = __instance;
        VRCanvases.ScanSoon();
    }
}

[HarmonyPatch(typeof(TMP_Dropdown), nameof(TMP_Dropdown.Show))]
internal static class DropdownPatch
{
    // The open list is a new canvas, and it would be invisible until the next scan.
    private static void Postfix() => VRCanvases.ScanSoon();
}

/// <summary>Injury, cold and other full-view effects are drawn on a quad fitted to the monitor. This fits it to the headset.</summary>
[HarmonyPatch(typeof(CameraQuad), nameof(CameraQuad.LateUpdate))]
internal static class CameraQuadPatch
{
    private const float Distance = 0.4f;
    private const float HalfAngle = 52f;

    private static bool Prefix(CameraQuad __instance)
    {
        if (!VRSession.Running || !VRRig.Camera)
            return true;

        Transform camera = VRRig.Camera.transform;
        Transform quad = __instance.transform;
        float distance = Distance * VRRig.Scale;
        quad.SetPositionAndRotation(camera.position + camera.forward * distance, camera.rotation);
        Vector3 parent = quad.parent ? quad.parent.lossyScale : Vector3.one;
        float size = 2f * distance * Mathf.Tan(HalfAngle * Mathf.Deg2Rad);
        quad.localScale = new Vector3(size / parent.x, size / parent.y, 1f);
        return false;
    }
}

[HarmonyPatch(typeof(UIPlayerNames), nameof(UIPlayerNames.UpdateName))]
internal static class PlayerNamePatch
{
    private static void Postfix(UIPlayerNames __instance, int index, Vector3 position)
    {
        if (VRSession.Running && index < __instance.playerNameText.Length && __instance.playerNameText[index])
            VRCanvases.PinToWorld(__instance.playerNameText[index].transform, position);
    }
}

/// <summary>The crosshair marks the middle of the monitor. In VR the dot at the end of the hand's aim replaces it.</summary>
[HarmonyPatch(typeof(GUIManager), nameof(GUIManager.SetReticle))]
internal static class ReticlePatch
{
    private static void Prefix(ref GameObject activeReticle)
    {
        if (VRSession.Running)
            activeReticle = null;
    }
}

/// <summary>Wheels compare the stick with each slice's direction, which has to be measured on the panel and not in the world.</summary>
[HarmonyPatch(typeof(UIWheelSlice), nameof(UIWheelSlice.GetUpVector))]
internal static class WheelPatch
{
    private static void Postfix(UIWheelSlice __instance, ref Vector3 __result)
    {
        if (!VRSession.Running)
            return;
        Vector3 up = Quaternion.Inverse(VRCanvases.Facing) * __instance.transform.up;
        __result = Quaternion.Euler(0f, 0f, __instance.offsetRotation) * up;
    }
}

[HarmonyPatch(typeof(PointPinger), nameof(PointPinger.TryGetPingHit))]
internal static class PingPatch
{
    private static bool Prefix(out RaycastHit hit, ref bool __result)
    {
        hit = default;
        if (!VRAim.Available)
            return true;
        __result = Physics.Raycast(VRAim.Ray, out hit, Mathf.Infinity, HelperFunctions.terrainMapMask);
        return false;
    }
}

[HarmonyPatch(typeof(RescueHook), nameof(RescueHook.GetMiddleScreenRay))]
internal static class RescueHookPatch
{
    private static bool Prefix(ref Ray __result)
    {
        if (!VRAim.Available)
            return true;
        __result = VRAim.Ray;
        return false;
    }
}

/// <summary>
/// Shows the headset's view in the game's window, for recording and for people watching. Unity has this built in, but
/// PEAK ships without a working copy of the shader it needs, so the window would only show sky.
/// </summary>
[HarmonyPatch]
internal static class MirrorPatch
{
    private static MethodBase TargetMethod() =>
        AccessTools.Method(AccessTools.TypeByName("UnityEngine.Experimental.Rendering.XRMirrorView"), "RenderMirrorView");

    private static bool Prefix(CommandBuffer cmd, Camera camera, Material mat, XRDisplaySubsystem display)
    {
        if (display == null || !display.running || camera.targetTexture || (mat && mat.shader.isSupported))
            return true;

        // Unity has already worked out which part of the eye fills the window without stretching.
        if (!display.GetMirrorViewBlitDesc(null, out XRDisplaySubsystem.XRMirrorViewBlitDesc view, XRMirrorViewBlitMode.LeftEye) || view.blitParamsCount < 1)
            return false;
        view.GetBlitParameter(0, out XRDisplaySubsystem.XRBlitParams eye);
        if (eye.srcTex)
        {
            // The window counts rows from the other end than textures do, so read the picture from the bottom up.
            Rect part = eye.srcRect;
            cmd.Blit(eye.srcTex, BuiltinRenderTextureType.CameraTarget, new Vector2(part.width, -part.height), new Vector2(part.x, part.yMax));
        }
        return false;
    }
}

/// <summary>Buttons are drawn as ones on a keyboard or a gamepad, neither of which the player is holding.</summary>
[HarmonyPatch(typeof(InputIcon), nameof(InputIcon.SetText))]
internal static class ButtonHintPatch
{
    private static void Postfix(InputIcon __instance)
    {
        if (!VRSession.Running)
            return;
        if (__instance.text)
            __instance.text.enabled = false;
        if (__instance.hold)
            __instance.hold.SetActive(false);
    }
}

/// <summary>Menus that are only built when they open come with a backdrop of their own.</summary>
[HarmonyPatch(typeof(MenuWindow), nameof(MenuWindow.Open))]
internal static class MenuBackdropPatch
{
    private static void Postfix(MenuWindow __instance)
    {
        if (VRSession.Running)
            VRCanvases.HideShading(__instance.transform);
    }
}

/// <summary>
/// The title menu's signpost rises out of the ground once PEAK is online. Up close in a headset that only gets in the
/// way, so it's simply there.
/// </summary>
[HarmonyPatch(typeof(MainMenuPageHandler), nameof(MainMenuPageHandler.Update))]
internal static class TitleSignPatch
{
    private const float LongestIntro = 12f;
    private const float Step = 0.25f;

    private static Animator finished;

    private static void Postfix(MainMenuPageHandler __instance)
    {
        Animator intro = __instance.IntroAnimation;
        if (!VRSession.Running || !intro || intro == finished || !intro.isActiveAndEnabled || !intro.GetBool(MainMenuPageHandler.Connected))
            return;
        finished = intro;
        bool events = intro.fireEvents;
        intro.fireEvents = false;
        for (float time = 0f; time < LongestIntro; time += Step)
            intro.Update(Step);
        intro.fireEvents = events;
    }
}
