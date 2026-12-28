using System.Collections.Generic;
using System.Linq;
using PeakVR.Game;
using PeakVR.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
using UnityEngine.InputSystem.XInput;
using UnityEngine.InputSystem.XR;

namespace PeakVR.XR;

/// <summary>
/// Presents the two motion controllers to PEAK as one Xbox pad. That way every binding, rebind, menu, wheel
/// and button prompt in the game works without PEAK knowing about VR, and A/B/X/Y match Touch controllers.
/// </summary>
public static class VirtualGamepad
{
    private const int PauseFrames = 3;

    private static Gamepad pad;
    private static bool devicesChanged = true;
    private static int pausePulse;

    /// <summary>Both sticks clicked this close together mean the menu, rather than running and pinging.</summary>
    private const float TogetherTime = 0.15f;
    private static float leftClickedAt = -1f, rightClickedAt = -1f;
    private static bool sticksTogether;
    private static bool pingWaiting;
    private static int pingPulse;

    public static void Enable()
    {
        if (pad != null)
            return;

        pad = InputSystem.AddDevice<XInputController>("PeakVR Controllers");
        InputSystem.onBeforeUpdate += BeforeUpdate;
        InputSystem.onDeviceChange += OnDeviceChange;

        // People often have another window focused on the monitor while wearing a headset.
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        Application.runInBackground = true;
    }

    private static void OnDeviceChange(InputDevice device, InputDeviceChange change)
    {
        if (change == InputDeviceChange.Added)
            devicesChanged = true;
    }

    private static void BeforeUpdate()
    {
        if (!VRSession.Running || InputState.currentUpdateType == InputUpdateType.BeforeRender || !VRInput.PollButtons())
            return;

        RemoveRawControllers();
        InputSystem.QueueStateEvent(pad, BuildState());
    }

    /// <summary>
    /// PEAK still has Unity's template bindings for raw XR controllers, which would double up with ours
    /// (either thumbstick walks, B or Y jumps). Headset poses come from UnityEngine.XR, so nothing else needs these.
    /// </summary>
    private static void RemoveRawControllers()
    {
        if (!devicesChanged)
            return;

        devicesChanged = false;
        List<InputDevice> raw = InputSystem.devices.Where(d => d is XRController or XRHMD).ToList();
        foreach (InputDevice device in raw)
            InputSystem.RemoveDevice(device);
    }

    private static GamepadState BuildState()
    {
        VRController left = VRInput.Left;
        VRController right = VRInput.Right;
        bool menu = VRCanvases.MenuOpen;
        bool wheel = VRCanvases.WheelOpen;
        bool spectating = VRRig.Spectating;
        VRController use = VRInput.Get(VRItems.UseHand), other = VRInput.Get(1 - VRItems.UseHand);

        var state = new GamepadState { leftStick = left.Stick };

        state = state
            .WithButton(GamepadButton.South, right.Primary.Held)
            .WithButton(GamepadButton.East, right.Secondary.Held)
            .WithButton(GamepadButton.West, left.Primary.Held);

        bool wereTogether = sticksTogether;
        ReadSticks(left, right);
        // SteamVR keeps the Quest's own menu button for itself, so Y does the job. PEAK drops things with that one, but
        // here you open your hand for that. Clicking both sticks works as well, for controllers with fewer buttons.
        if (left.Menu.Pressed || right.Menu.Pressed || left.Secondary.Pressed || (sticksTogether && !wereTogether))
            pausePulse = PauseFrames;
        if (pausePulse > 0)
        {
            pausePulse--;
            state = state.WithButton(GamepadButton.Start);
        }

        if (menu)
        {
            // The triggers click the laser pointer here, so the grips flip between tabs.
            // A hand that's keeping you on a cliff while you pause doesn't count.
            return state
                .WithButton(GamepadButton.LeftShoulder, left.Grip.Held && !VRClimber.IsHolding(0))
                .WithButton(GamepadButton.RightShoulder, right.Grip.Held && !VRClimber.IsHolding(1));
        }

        if (wheel)
        {
            state.rightStick = right.Stick;
            return state;
        }

        if (spectating)
        {
            return state
                .WithButton(GamepadButton.LeftShoulder, left.Trigger.Held)
                .WithButton(GamepadButton.RightShoulder, right.Trigger.Held)
                .WithButton(GamepadButton.DpadLeft, right.Stick.x < -0.6f)
                .WithButton(GamepadButton.DpadRight, right.Stick.x > 0.6f);
        }

        // PEAK's main action belongs to whichever hand has the item in it.
        state.rightTrigger = use.Trigger.Held ? 1f : 0f;
        state.leftTrigger = other.Trigger.Held ? 1f : 0f;
        return state
            .WithButton(GamepadButton.LeftStick, left.StickClick.Held && !sticksTogether)
            .WithButton(GamepadButton.RightStick, pingPulse > 0);
    }

    /// <summary>
    /// Tells a ping from the first half of a double click by waiting a moment. Running can start straight away, since
    /// it does nothing until the player moves.
    /// </summary>
    private static void ReadSticks(VRController left, VRController right)
    {
        float now = Time.unscaledTime;
        if (left.StickClick.Pressed)
            leftClickedAt = now;
        if (right.StickClick.Pressed)
        {
            rightClickedAt = now;
            pingWaiting = true;
        }
        sticksTogether = left.StickClick.Held && right.StickClick.Held && (sticksTogether || Mathf.Abs(leftClickedAt - rightClickedAt) < TogetherTime);
        if (sticksTogether)
            pingWaiting = false;
        if (pingPulse > 0)
            pingPulse--;
        if (!pingWaiting || now - rightClickedAt < TogetherTime)
            return;
        pingWaiting = false;
        pingPulse = PauseFrames;
    }

    /// <summary>The laser pointer replaces the mouse in VR; leaving both on makes them fight over what's hovered.</summary>
    public static void DisableMouse(InputSystemUIInputModule module)
    {
        if (module == null || module.point == null)
            return;
        module.point = null;
        module.leftClick = null;
        module.rightClick = null;
        module.middleClick = null;
        module.scrollWheel = null;
        module.trackedDevicePosition = null;
        module.trackedDeviceOrientation = null;
    }
}
