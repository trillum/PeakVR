using System;
using PeakVR.XR;
using UnityEngine;

namespace PeakVR.Game;

public class RightController : MonoBehaviour
{
    public void Start()
    {
        
    }

    public void Update()
    {
        gameObject.transform.position = VRControllerTracker.leftController.position;
        gameObject.transform.rotation = VRControllerTracker.leftController.rotation;
    }
}