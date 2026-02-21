using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Management;

namespace PeakVR.XR
{
    public class VRHaptics : MonoBehaviour
    {
        public static void PulseController(XRNode node, float amplitude, float duration)
        {
            InputDevice device = node switch
            {
                XRNode.LeftHand => InputDevices.GetDeviceAtXRNode(XRNode.LeftHand),
                XRNode.RightHand => InputDevices.GetDeviceAtXRNode(XRNode.RightHand),
                _ => new InputDevice()
            };

            if (device.isValid)
            {
                device.SendHapticImpulse(0, amplitude, duration);
            }
        }

        public static void TriggerHaptic(XRNode node, float amplitude, float frequency, float duration)
        {
            InputDevice device = node switch
            {
                XRNode.LeftHand => InputDevices.GetDeviceAtXRNode(XRNode.LeftHand),
                XRNode.RightHand => InputDevices.GetDeviceAtXRNode(XRNode.RightHand),
                _ => new InputDevice()
            };

            if (device.isValid)
            {
                HapticCapabilities capabilities;
                if (device.TryGetHapticCapabilities(out capabilities))
                {
                    if (capabilities.supportsImpulse)
                    {
                        device.SendHapticImpulse(0, amplitude, duration);
                    }
                    else if (capabilities.supportsBuffer)
                    {
                        // Create haptic buffer
                        byte[] buffer = CreateHapticBuffer(amplitude, frequency, duration);
                        device.SendHapticBuffer(0, buffer);
                    }
                }
            }
        }

        private static byte[] CreateHapticBuffer(float amplitude, float frequency, float duration)
        {
            // Create a simple haptic buffer (vibrates at specified frequency)
            int sampleCount = Mathf.CeilToInt(duration * 320f); // 320Hz typical sample rate
            byte[] buffer = new byte[sampleCount];

            for (int i = 0; i < sampleCount; i++)
            {
                float time = i / 320f;
                float value = Mathf.Sin(2 * Mathf.PI * frequency * time) * amplitude;
                buffer[i] = (byte)(Mathf.Clamp01(value) * 255);
            }

            return buffer;
        }
    }
}