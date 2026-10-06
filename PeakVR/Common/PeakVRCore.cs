using System;
using System.Collections.Generic;
using System.Reflection;
using PeakVR.Game;
using PeakVR.XR;
using UnityEngine;
using UnityEngine.InputSystem.XR;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using InputDevice = UnityEngine.InputSystem.InputDevice;

namespace PeakVR.Common;

public class PeakVRCore : MonoBehaviour
{
    public static PeakVRCore Instance;
    
    public GameObject trackingRoot;
    public GameObject headHolder;
    
    private readonly KeyCode _toggleVrKey = KeyCode.F3;
    private readonly KeyCode _toggleMirrorKey = KeyCode.F4;
    
    private Loaders.VrTogglerManager? _vrTogglerManager;
    
    public static void Create() { new GameObject("PeakVRManager").AddComponent<PeakVRCore>(); }
    
    private void Awake()
    {
        Instance = this;
        SceneManager.sceneLoaded += OnSceneLoaded;
        Application.onBeforeRender += OnBeforeRenderUpdate;
        DontDestroyOnLoad(gameObject);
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
        Controllers.Refresh();
        SetPositionTrackingEnabled(positionTrackingEnabled: false);
        
        // // create Origin
        // GameObject xrOriginGO = new GameObject("XR Origin");
        //
        // // create Camera Offset
        // GameObject cameraOffsetGO = new GameObject("Camera Offset");
        // cameraOffsetGO.transform.SetParent(xrOriginGO.transform);
        // cameraOffsetGO.transform.localPosition = Vector3.zero;
        //
        // // add camera to offset
        // Camera.main.transform.parent = cameraOffsetGO.transform;
    }
    
    private void Update()
    {
        if (Input.GetKeyDown(_toggleVrKey))
        {
            _vrTogglerManager?.ToggleVr();
        }
        
        // if (Input.GetKeyDown(_toggleMirrorKey))
        // {
        //     gameObject.GetComponent<DisplayMirror>().enabled =
        //         !gameObject.GetComponent<DisplayMirror>().enabled;
        // }
        
        if (SceneManager.GetActiveScene().name == "Title")
        {
            var cam = Camera.main;
            if (cam != null)
            {
                cam.transform.localRotation = Hmd.GetRotation();
                cam.transform.localPosition = Hmd.GetPosition();
            }
        }
        // else
        // {
        //     var cam = Camera.main;
        //     if (cam != null)
        //     {
        //         cam.transform.localRotation = Hmd.GetRotation();
        //         cam.transform.localPosition = Hmd.GetPosition();
        //     }
        // }

        var devices = new List<UnityEngine.XR.InputDevice>();
        InputDevices.GetDevices(devices);

        foreach (var d in devices)
            Debug.Log($"Device: {d.name} | {d.characteristics}");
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
    
    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Single)
        {
            trackingRoot = new GameObject("TrackingRoot");
            trackingRoot.transform.position = Camera.main.transform.position;
            trackingRoot.transform.rotation = Camera.main.transform.rotation;
        
            headHolder = new GameObject("HeadHolder");
            headHolder.transform.parent = trackingRoot.transform;
            Camera.main.transform.parent = headHolder.transform;
            
            var leftController = new GameObject("LeftController").AddComponent<LeftController>();
            var rightController = new GameObject("RightController").AddComponent<UIPointer>().gameObject
                .AddComponent<RightController>();
            leftController.transform.parent = trackingRoot.transform;
            rightController.transform.parent = trackingRoot.transform;
            
            new GameObject("DisplayMirror").AddComponent<DisplayMirror>();

            if (scene.name == "Title")
            {
                var mainMenuCanvas = GameObject.Find("MainMenu").transform.Find("Canvas").GetComponent<Canvas>();
                mainMenuCanvas.renderMode = RenderMode.WorldSpace;
                mainMenuCanvas.transform.position = new Vector3(98.678f, 244.1552f, 253.7102f);
                mainMenuCanvas.transform.localScale = new Vector3(0.01f, 0.01f, 0.01f);
                var vignette = mainMenuCanvas.transform.Find("Vignette ");
                vignette.gameObject.SetActive(false);
                trackingRoot.transform.position = new Vector3(352.5851f, 481.2683f, 167.2153f);
                trackingRoot.transform.rotation = Quaternion.Euler(356.7415f, 2.7997f, 0.178f);
            }
        }
    }
    
    private void OnBeforeRenderUpdate()
    {
            
    }
}
