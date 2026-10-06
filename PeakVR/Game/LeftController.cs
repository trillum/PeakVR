using PeakVR.Common;
using PeakVR.XR;
using UnityEngine;
using UnityEngine.XR;

namespace PeakVR.Game;

public class LeftController : MonoBehaviour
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
        go.transform.localScale = new Vector3(0.1f, 0.1f, 0.1f);    }

    public void Update()
    {
        InputDevice left = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
        if (left.isValid)
        {
            if (left.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 leftPos))
            {
                // transform.position = cam.transform.position + cam.transform.rotation * leftPos;
                Debug.Log(leftPos);
                transform.position = PeakVRCore.Instance.trackingRoot.transform.position
                                     + PeakVRCore.Instance.trackingRoot.transform.rotation
                                     * leftPos;
            }

            if (left.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion leftRot))
            {
                // transform.rotation = cam.transform.rotation * leftRot;
                Debug.Log(leftRot);
                transform.rotation = PeakVRCore.Instance.trackingRoot.transform.rotation * leftRot;
            }
        }
    }
}