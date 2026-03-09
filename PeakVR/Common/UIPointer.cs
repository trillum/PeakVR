using System.Collections.Generic;
using PeakVR.Game;
using PeakVR.XR;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR;

namespace PeakVR.Common;

public class UIPointer : MonoBehaviour
{
    public Camera vrCamera; // Your HMD camera
    public float maxDistance = 15f;
    public LineRenderer line; // Optional, to show pointer ray

    private PointerEventData pointerData;
    private List<RaycastResult> raycastResults = new List<RaycastResult>();
    private EventSystem eventSystem;

    void Awake()
    {
        eventSystem = EventSystem.current ?? new GameObject("EventSystem").AddComponent<EventSystem>();
        if (EventSystem.current == null)
        {
            eventSystem = EventSystem.current;
            eventSystem.gameObject.AddComponent<StandaloneInputModule>();
        }

        pointerData = new PointerEventData(eventSystem);
        vrCamera = Camera.main;
        
        line = gameObject.AddComponent<LineRenderer>();
        line.positionCount = 2;
        line.startWidth = 0.1f;
        line.endWidth = 0.1f;

        // Create transparent material
        Material mat = new Material(Shader.Find("Sprites/Default"));
            
        // Red with transparency (alpha = 0.4f)
        mat.color = new Color(1f, 0f, 0f, 0.4f);
        line.material = mat;
    }

    void Update()
    {
        // 1. Cast a ray from the controller
        Ray ray = new Ray(
            transform.position, 
            transform.forward
            );
        
        if (line) line.SetPosition(0, ray.origin);

        // 2. Set pointer data
        pointerData.Reset();
        pointerData.position = vrCamera.WorldToScreenPoint(ray.origin + ray.direction * maxDistance);

        // 3. Perform a UI raycast
        raycastResults.Clear();
        var canvases = GameObject.FindObjectsOfType<Canvas>();
        foreach (var canvas in canvases)
        {
            if (canvas.renderMode != RenderMode.WorldSpace) continue;

            var gr = canvas.GetComponent<GraphicRaycaster>();
            if (gr == null) continue;

            gr.Raycast(pointerData, raycastResults);
        }

        // 4. Find closest hit
        if (raycastResults.Count > 0)
        {
            RaycastResult closest = raycastResults[0];
            foreach (var r in raycastResults)
                if (r.distance < closest.distance) closest = r;

            pointerData.pointerCurrentRaycast = closest;

            // Optional: show line
            if (line) line.SetPosition(1, closest.worldPosition);

            // 5. Handle click input (example: trigger button)
            if (Controllers.leftDevice.TryGetFeatureValue(CommonUsages.triggerButton, out bool pressed)) // Replace with your input
            {
                if (pressed)
                {
                    ExecuteEvents.Execute(closest.gameObject, pointerData, ExecuteEvents.pointerClickHandler);
                }
            }
        }
        else if (line)
        {
            line.SetPosition(1, ray.origin + ray.direction * maxDistance);
        }
    }
}