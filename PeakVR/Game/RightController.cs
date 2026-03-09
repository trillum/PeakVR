using System;
using PeakVR.XR;
using UnityEngine;
using UnityEngine.XR;

namespace PeakVR.Game;

public class RightController : MonoBehaviour
{
    public static GameObject localController;

    private Camera cam;
    public void Awake()
    {
        localController = gameObject;
    }

    public void Start()
    {
        cam = Camera.main;

        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.transform.parent = gameObject.transform;
        go.transform.position = gameObject.transform.position;
        go.transform.localScale = new Vector3(0.1f, 0.1f, 0.1f);
    }

    public void Update()
    {
        InputDevice right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        if (right.isValid)
        {
            if (right.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 rightPos))
            {
                transform.position = cam.transform.position + cam.transform.rotation * rightPos;
                Debug.Log(rightPos);
            }

            if (right.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion rightRot))
            {
                transform.rotation = cam.transform.rotation * rightRot;
                Debug.Log(rightRot);
            }
        }
    }
}
