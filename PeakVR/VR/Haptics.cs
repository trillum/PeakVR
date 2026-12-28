using UnityEngine;
using UnityEngine.XR;

namespace PeakVR.XR;

public static class Haptics
{
    public static void Pulse(VRController controller, float strength, float seconds)
    {
        strength = Mathf.Clamp01(strength * VRSettings.Vibration.Value);
        if (strength <= 0.01f)
            return;

        InputDevice device = InputDevices.GetDeviceAtXRNode(controller.Node);
        if (device.isValid)
            device.SendHapticImpulse(0, strength, seconds);
    }

    public static void PulseBoth(float strength, float seconds)
    {
        Pulse(VRInput.Left, strength, seconds);
        Pulse(VRInput.Right, strength, seconds);
    }
}
