using PeakVR.Game;
using UnityEngine;
using UnityEngine.UI;

namespace PeakVR.UI;

/// <summary>Things that fill the whole view: fades between scenes, the comfort vignette and binoculars.</summary>
public static class VRScreenEffects
{
    private const float WidestView = 62f;
    private const float NarrowestView = 26f;

    private static MeshRenderer fade;
    private static MeshRenderer vignette;
    private static float vignetteAmount;

    /// <summary>The loading screen currently up, set by a patch when PEAK creates one.</summary>
    public static LoadingScreen Loading { get; set; }

    public static bool IsLoading => Loading && Loading.canvas.enabled && Loading.group.alpha > 0.5f;

    public static void Tick()
    {
        Camera camera = VRCanvases.Overlay;
        if (!camera)
            return;
        if (!fade || !vignette)
        {
            fade = VRShapes.Create("Fade", VRShapes.Disc(), camera.transform, VRCanvases.Layer, -1000);
            fade.transform.localPosition = Vector3.forward;
            fade.transform.localScale = Vector3.one * 10f;
            vignette = VRShapes.Create("Vignette", VRShapes.Surround(), camera.transform, VRCanvases.Layer, -950);
            vignette.transform.localPosition = Vector3.forward;
        }

        Color cover = Cover();
        if (VRBinoculars.Active)
            cover = Color.black;
        VRShapes.Tint(fade, cover);
        UpdateVignette();
    }

    /// <summary>PEAK fades by covering the monitor, but in VR that would leave the world visible around the panel.</summary>
    private static Color Cover()
    {
        Color cover = Color.clear;
        if (Loading && Loading.canvas.enabled)
            cover = Covered(Loading.group);

        if (Transitions.instance && Transitions.instance.transitions != null)
        {
            foreach (Transition transition in Transitions.instance.transitions)
            {
                if (transition is not Transition_CanvasGroup { gr: { } group } || !group || !transition.gameObject.activeInHierarchy)
                    continue;
                Color color = Covered(group);
                if (color.a > cover.a)
                    cover = color;
            }
        }
        return cover;
    }

    private static Color Covered(CanvasGroup group)
    {
        // A plain coloured image is the fade itself; a picture is a loading card, which looks best on black.
        var image = group.GetComponentInChildren<Image>();
        Color color = image && !image.sprite ? image.color : Color.black;
        color.a = group.alpha;
        return color;
    }

    private static void UpdateVignette()
    {
        float speed = Mathf.InverseLerp(1f, 6f, VRRig.ArtificialSpeed);
        float wanted = Mathf.Max(speed, VRLocomotion.SmoothTurnAmount * 0.8f, VRLocomotion.SnapBlink);
        wanted *= VRRig.InBody && !VRCanvases.MenuOpen ? VRSettings.Vignette.Value : 0f;
        float rate = wanted > vignetteAmount ? 12f : 4f;
        vignetteAmount = Mathf.Lerp(vignetteAmount, wanted, Utils.Smooth(rate, Time.unscaledDeltaTime));

        float angle = Mathf.Lerp(WidestView, NarrowestView, vignetteAmount);
        vignette.transform.localScale = Vector3.one * Mathf.Tan(angle * Mathf.Deg2Rad);
        VRShapes.Tint(vignette, new Color(0f, 0f, 0f, Mathf.Clamp01(vignetteAmount * 5f)));
    }
}
