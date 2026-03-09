// using PeakVR.Common;
// using UnityEngine;
// using UnityEngine.XR;
//
// namespace PeakVR.Game;
//
// public class ControllerTracker : MonoBehaviour
// {
//
//     public static GameObject leftController;
//     public static GameObject rightController;
//     
//     void Start()
//     {
//         // Create the same hierarchy as VRHandler
//
//         
//         // Add spheres to visualize
//         CreateControllerVisual(leftController);
//         CreateControllerVisual(rightController);
//     }
//     
//     void CreateControllerVisual(GameObject controller)
//     {
//         GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
//         sphere.transform.parent = controller.transform;
//         sphere.transform.localPosition = Vector3.zero;
//         sphere.transform.localScale = new Vector3(0.3f, 0.3f, 0.3f);
//     }
//     
//     void Update()
//     {
//         // Left controller
//         UpdateController(XRNode.LeftHand, leftController);
//         
//         // Right controller
//         UpdateController(XRNode.RightHand, rightController);
//     }
//     
//     void UpdateController(XRNode node, GameObject controllerObj)
//     {
//         InputDevice device = InputDevices.GetDeviceAtXRNode(node);
//         if (!device.isValid) return;
//         
//         // Get tracking space values
//         if (device.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 devicePos))
//         {
//             // Convert to world space using tracking root
//             controllerObj.transform.position = PeakVRCore.Instance.trackingRoot.transform.TransformPoint(devicePos);
//         }
//         
//         if (device.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion deviceRot))
//         {
//             // Apply rotation (with optional offset)
//             controllerObj.transform.rotation = PeakVRCore.Instance.trackingRoot.transform.rotation * deviceRot;
//         }
//     }
// }