using PeakVR.Game;
using PeakVR.Network;
using PeakVR.UI;
using PeakVR.XR;
using UnityEngine;

namespace PeakVR.Common;

/// <summary>Runs PeakVR's per-frame work ahead of PEAK's own scripts.</summary>
[DefaultExecutionOrder(-100)]
public class PeakVRCore : MonoBehaviour
{
    private static volatile bool quit;
    private bool startVR;

    /// <summary>Closes PEAK from the main thread, which is the only one Unity listens to.</summary>
    public static void QuitSoon() => quit = true;

    public static void Create(bool startVR)
    {
        var host = new GameObject("PeakVR") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(host);
        host.AddComponent<PeakVRCore>().startVR = startVR;
        host.AddComponent<PeakVRLateCore>();
        // Also for players on a flat screen, who still get to see everyone else's hands.
        host.AddComponent<HandSync>();
    }

    private void Start()
    {
        if (!startVR || !VRSession.Start())
            return;
        VRRig.Initialize();
        VirtualGamepad.Enable();
        Application.onBeforeRender += BeforeRender;
    }

    private void OnApplicationQuit() => VRSession.Stop();

    private void Update()
    {
        if (quit)
        {
            quit = false;
            Application.Quit();
        }

        VRSession.Update();
        if (!VRSession.Running)
            return;

        RopeSwing.Restore();
        VRRig.MeasurePlayer();
        VRBody.Tick();
        VRLocomotion.UpdateTurning();
        Character character = Character.localCharacter;
        if (!character || !character._refsInitialized)
            return;
        VRRig.CountSteps(character);
        VRInteraction.Tick(character);
        VRClimber.Tick(character);
    }

    private void FixedUpdate()
    {
        Character character = Character.localCharacter;
        if (VRSession.Running && character && character._refsInitialized)
            VRRig.CountSteps(character);
    }

    /// <summary>Uses the newest head pose right before drawing, which is what keeps the world still when you turn.</summary>
    private static void BeforeRender()
    {
        if (!VRSession.Running)
            return;
        VRInput.PollPoses();
        VRRig.Apply();
        VRAvatar.Place();
        VRHands.Place();
        VRWrist.Place(out _);
        VRBackpack.Place(0f);
        if (Character.localCharacter)
            VRItems.PlaceHeldItem(Character.localCharacter);
        VRPackSlots.Place();
        VRBelt.Place();
    }
}

/// <summary>The half that has to run after PEAK's own scripts.</summary>
[DefaultExecutionOrder(1000)]
public class PeakVRLateCore : MonoBehaviour
{
    private void FixedUpdate()
    {
        Character character = Character.localCharacter;
        if (!VRSession.Running || !character || !character._refsInitialized)
            return;
        VRClimber.FixedTick(character);
        VRRig.BeforePhysics(character);
    }

    private void LateUpdate()
    {
        if (!VRSession.Running)
            return;
        VRCameras.Tick();
        RopeSwing.Tick(Time.deltaTime);
        Character character = Character.localCharacter;
        VRHands.Update(character);
        if (character)
            VRItems.PlaceHeldItem(character);
        VRBackpack.Place(Time.deltaTime);
        VRBackpack.ShowSlots(character);
        VRBinoculars.Tick();
        VRScreenEffects.Tick();
        VRWrist.Tick();
        VRBelt.Tick(character);
        VRPrompts.Tick();
        VRHighlight.Tick(character);
        VRCanvases.Tick();
        VRPointer.Tick();
        ModWarning.Tick();
    }
}
