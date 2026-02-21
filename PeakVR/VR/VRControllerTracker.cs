namespace PeakVR.XR;

using UnityEngine;
using UnityEngine.XR;

public class VRControllerTracker : MonoBehaviour
{
    public static Transform leftController;
    public static Transform rightController;

    void LateUpdate()
    {
        // Left controller
        InputDevice left = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
        if (left.isValid)
        {
            if (left.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 leftPos))
                leftController.localPosition = leftPos;

            if (left.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion leftRot))
                leftController.localRotation = leftRot;
        }

        // Right controller
        InputDevice right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (right.isValid)
        {
            if (right.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 rightPos))
                rightController.localPosition = rightPos;

            if (right.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion rightRot))
                rightController.localRotation = rightRot;
        }
    }
}