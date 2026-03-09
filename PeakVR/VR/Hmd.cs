using UnityEngine;
using UnityEngine.XR;

namespace PeakVR.XR;

public class Hmd
{
    public static Quaternion GetRotation()
    {
        InputDevice hmd = InputDevices.GetDeviceAtXRNode(XRNode.Head);
        if (hmd.isValid && hmd.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion rot))
        {
            return rot;
        }

        return Quaternion.identity;
    }
    
    public static Vector3 GetPosition()
    {
        InputDevice hmd = InputDevices.GetDeviceAtXRNode(XRNode.Head);
        if (hmd.isValid && hmd.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 pos))
        {
            return pos;
        }

        return Vector3.zero;
    }
}