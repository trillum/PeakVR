using System;
using System.Reflection;
using PeakVR.Game;
using PeakVR.XR;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PeakVR.Common;

public class PeakVRCore : MonoBehaviour
{
    private readonly KeyCode _toggleVrKey = KeyCode.F3;
    
    private Loaders.VrTogglerManager? _vrTogglerManager;
    
    public static void Create() { new GameObject("PeakVRManager").AddComponent<PeakVRCore>(); }
    
    private void Awake()
    {
        DontDestroyOnLoad(gameObject);
        gameObject.AddComponent<VRControllerTracker>();
        gameObject.AddComponent<GamePatches>();
    }
    
    private void OnDestroy()
    {
        Debug.Log("PeakVRManager has been destroyed. This shouldn't have happened.");
        Application.Quit();
    }
    
    private void Start()
    {
        // _refreshRateProperty = (Type.GetType("UnityEngine.XR.XRDevice, UnityEngine.XRModule") ?? Type.GetType("UnityEngine.XR.XRDevice, UnityEngine.VRModule") ?? Type.GetType("UnityEngine.VR.VRDevice, UnityEngine.VRModule") ?? Type.GetType("UnityEngine.VR.VRDevice, UnityEngine"))?.GetProperty("refreshRate");
        // _vrUi = UuvrBehaviour.Create<VrUiManager>(((Component)this).transform);
        // _thingDisabler = UuvrBehaviour.Create<ThingDisabler>(((Component)this).transform);
        _vrTogglerManager = new Loaders.VrTogglerManager();
        SetPositionTrackingEnabled(positionTrackingEnabled: false);
    }
    
    private void Update()
    {
        if (Input.GetKeyDown(_toggleVrKey))
        {
            _vrTogglerManager?.ToggleVr();
        }
        // UpdatePhysicsRate();
    }
    
    private static void SetPositionTrackingEnabled(bool positionTrackingEnabled)
    {
        Type type = Type.GetType("UnityEngine.XR.InputTracking, UnityEngine.XRModule") ?? Type.GetType("UnityEngine.XR.InputTracking, UnityEngine.VRModule") ?? Type.GetType("UnityEngine.VR.InputTracking, UnityEngine.VRModule") ?? Type.GetType("UnityEngine.VR.InputTracking, UnityEngine");
        if (type != null)
        {
            PropertyInfo property = type.GetProperty("disablePositionalTracking");
            if (property != null)
            {
                property.SetValue(null, !positionTrackingEnabled, null);
            }
            else
            {
                Debug.LogWarning((object)"Failed to get property disablePositionalTracking");
            }
        }
        else
        {
            Debug.LogWarning((object)"Failed to get type UnityEngine.XR.InputTracking");
        }
    }
}