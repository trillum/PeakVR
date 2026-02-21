using PeakVR.XR;
using UnityEngine;

namespace PeakVR.Game;

public class LeftController : MonoBehaviour
{
    public void Start()
    {
        
    }

    public void Update()
    {
        gameObject.transform.position = VRControllerTracker.rightController.position;
        gameObject.transform.rotation = VRControllerTracker.rightController.rotation;
    }
}