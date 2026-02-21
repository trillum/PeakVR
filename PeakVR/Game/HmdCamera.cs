using System;
using PeakVR.XR;
using UnityEngine;
using UnityEngine.XR;

namespace PeakVR.Game;

public class HmdCamera : MonoBehaviour
{
    public Camera cam;
    
    public void Update()
    {
        if (cam == null)
        {
            cam = Camera.main;
        }
    }

    public void LateUpdate()
    {
        //Debug.Log((VRInputManager.Instance == null));
        if (cam == null) {return;}
        InputDevice hmd = InputDevices.GetDeviceAtXRNode(XRNode.Head);
        if (hmd.isValid && hmd.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion rot))
        {
            cam.transform.localRotation = rot;
        }
        
        if (hmd.isValid && hmd.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 pos))
        {
            cam.transform.localPosition = pos;
        }
    }
}