using pworld.Scripts;

namespace PeakVR.XR;

using UnityEngine;
using UnityEngine.UI;

public class DisplayMirror : MonoBehaviour
{
    private Camera cam; 
    private Camera mirrorCamera;
    private RenderTexture mirrorTexture;
    private Canvas mirrorCanvas;
    private RawImage mirrorRawImage;

    void Start()
    {
        cam = Camera.main;

        // 1. Create Render Texture matching screen resolution
        mirrorTexture = new RenderTexture(Screen.width, Screen.height, 24);
        mirrorTexture.name = "VRMirrorTexture";

        // 2. Create Mirror Camera
        GameObject camGO = new GameObject("VRMirrorCamera");
        mirrorCamera = camGO.AddComponent<Camera>();
        mirrorCamera.targetTexture = mirrorTexture;
        mirrorCamera.clearFlags = CameraClearFlags.Skybox;
        mirrorCamera.cullingMask = ~0; // Render everything
        mirrorCamera.transform.position = cam.transform.position;
        mirrorCamera.transform.rotation = cam.transform.rotation;

        // 3. Create Canvas
        GameObject canvasGO = new GameObject("VRMirrorCanvas");
        mirrorCanvas = canvasGO.AddComponent<Canvas>();
        mirrorCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        mirrorCanvas.sortingLayerID = -5555;
        CanvasScaler scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        canvasGO.AddComponent<GraphicRaycaster>();

        // 4. Create RawImage
        GameObject rawGO = new GameObject("VRMirrorRawImage");
        rawGO.transform.SetParent(canvasGO.transform);
        mirrorRawImage = rawGO.AddComponent<RawImage>();
        mirrorRawImage.texture = mirrorTexture;

        // Stretch RawImage to full screen
        RectTransform rt = mirrorRawImage.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    void LateUpdate()
    {
        if (cam == null)
        {
            cam = Camera.main;
        }
        
        if (cam != null && mirrorCamera != null)
        {
            // Follow VR headset
            mirrorCamera.transform.position = cam.transform.position;
            mirrorCamera.transform.rotation = cam.transform.rotation;

            // Update Render Texture if screen resized
            if (mirrorTexture.width != Screen.width || mirrorTexture.height != Screen.height)
            {
                mirrorTexture.Release();
                mirrorTexture.width = Screen.width;
                mirrorTexture.height = Screen.height;
                mirrorTexture.Create();
            }
        }
    }

    void OnDisable()
    {
        // Clean up mirror objects
        if (mirrorCamera != null)
        {
            Destroy(mirrorCamera.gameObject);
            mirrorCamera = null;
        }

        if (mirrorCanvas != null)
        {
            Destroy(mirrorCanvas.gameObject);
            mirrorCanvas = null;
        }

        if (mirrorTexture != null)
        {
            mirrorTexture.Release();
            Destroy(mirrorTexture);
            mirrorTexture = null;
        }
    }
}