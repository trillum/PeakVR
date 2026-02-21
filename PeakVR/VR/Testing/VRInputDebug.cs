using UnityEngine;
using UnityEngine.XR;

namespace PeakVR.XR.Testing
{
    public class VRInputDebug : MonoBehaviour
    {
        private InputDevice leftDevice;
        private InputDevice rightDevice;

        private void Update()
        {
            // Ensure devices are valid
            if (!leftDevice.isValid)
                leftDevice = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            if (!rightDevice.isValid)
                rightDevice = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        }

        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(10, 10, 400, 800));

            // --- Left Controller ---
            GUILayout.Label("Left Controller:");
            GUILayout.Label($"Trigger: {GetFloat(leftDevice, CommonUsages.trigger):F2}");
            GUILayout.Label($"Grip: {GetFloat(leftDevice, CommonUsages.grip):F2}");
            GUILayout.Label($"Joystick: {GetVector2(leftDevice, CommonUsages.primary2DAxis)}");
            GUILayout.Label($"Primary Button: {GetButton(leftDevice, CommonUsages.primaryButton)}");
            GUILayout.Label($"Secondary Button: {GetButton(leftDevice, CommonUsages.secondaryButton)}");
            GUILayout.Label($"Position: {GetPosition(leftDevice)}");
            GUILayout.Label($"Rotation: {GetRotation(leftDevice)}");

            if (GUILayout.Button("Pulse Left"))
            {
                Pulse(leftDevice, 0.5f, 0.1f);
            }

            GUILayout.Space(20);

            // --- Right Controller ---
            GUILayout.Label("Right Controller:");
            GUILayout.Label($"Trigger: {GetFloat(rightDevice, CommonUsages.trigger):F2}");
            GUILayout.Label($"Grip: {GetFloat(rightDevice, CommonUsages.grip):F2}");
            GUILayout.Label($"Joystick: {GetVector2(rightDevice, CommonUsages.primary2DAxis)}");
            GUILayout.Label($"Primary Button: {GetButton(rightDevice, CommonUsages.primaryButton)}");
            GUILayout.Label($"Secondary Button: {GetButton(rightDevice, CommonUsages.secondaryButton)}");
            GUILayout.Label($"Position: {GetPosition(rightDevice)}");
            GUILayout.Label($"Rotation: {GetRotation(rightDevice)}");

            if (GUILayout.Button("Pulse Right"))
            {
                Pulse(rightDevice, 0.5f, 0.1f);
            }

            GUILayout.EndArea();
        }

        // --- Helpers ---
        private float GetFloat(InputDevice device, InputFeatureUsage<float> feature)
        {
            if (device.isValid && device.TryGetFeatureValue(feature, out float value))
                return value;
            return 0f;
        }

        private Vector2 GetVector2(InputDevice device, InputFeatureUsage<Vector2> feature)
        {
            if (device.isValid && device.TryGetFeatureValue(feature, out Vector2 value))
                return value;
            return Vector2.zero;
        }

        private bool GetButton(InputDevice device, InputFeatureUsage<bool> feature)
        {
            if (device.isValid && device.TryGetFeatureValue(feature, out bool value))
                return value;
            return false;
        }

        private Vector3 GetPosition(InputDevice device)
        {
            if (device.isValid && device.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 pos))
                return pos;
            return Vector3.zero;
        }

        private Quaternion GetRotation(InputDevice device)
        {
            if (device.isValid && device.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion rot))
                return rot;
            return Quaternion.identity;
        }

        private void Pulse(InputDevice device, float amplitude, float duration)
        {
            if (device.isValid)
            {
                // Try to send haptic impulse
                if (device.TryGetHapticCapabilities(out HapticCapabilities caps) && caps.supportsImpulse)
                {
                    uint channel = 0;
                    device.SendHapticImpulse(channel, amplitude, duration);
                }
            }
        }
    }
}