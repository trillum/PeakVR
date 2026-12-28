using System;
using System.Collections.Generic;
using HarmonyLib;
using PeakVR.Game;
using PeakVR.XR;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace PeakVR.UI;

/// <summary>
/// The laser for menus, and the aiming dot while playing. Menus see it as an ordinary mouse pointer: a tiny camera
/// looks down the laser, and the pointer is always at the middle of what it sees.
/// </summary>
public static class VRPointer
{
    private const int EyeSize = 64;
    private const float MaxLaser = 3f;
    private const float DragAngle = 1.5f;
    /// <summary>In the menu's own units per second, at full tilt.</summary>
    private const float ScrollSpeed = 900f;
    private const float AimRange = 80f;

    private static readonly Vector2 EyeCenter = Vector2.one * (EyeSize * 0.5f);
    private static readonly List<GraphicRaycaster> Raycasters = new();
    private static readonly Action<BaseInputModule, PointerEventData, GameObject> UpdateHover =
        AccessTools.MethodDelegate<Action<BaseInputModule, PointerEventData, GameObject>>(
            AccessTools.Method(typeof(BaseInputModule), "HandlePointerExitAndEnter"), null, false);

    private static Camera eye;
    private static LineRenderer laser;
    private static MeshRenderer dot;
    private static PointerEventData pointer;
    private static EventSystem pointerSystem;
    private static bool useOffHand;
    private static bool pressed;
    private static Vector3 pressDirection;
    private static GameObject lastHovered;

    /// <summary>The camera every menu panel uses to work out what's being pointed at.</summary>
    public static Camera Eye
    {
        get
        {
            if (eye)
                return eye;
            var host = new GameObject("PeakVR Pointer");
            UnityEngine.Object.DontDestroyOnLoad(host);
            eye = host.AddComponent<Camera>();
            // Never draws anything. The texture only gives it a fixed size that doesn't depend on the monitor.
            eye.enabled = false;
            eye.targetTexture = new RenderTexture(EyeSize, EyeSize, 0) { name = "PeakVR Pointer" };
            eye.stereoTargetEye = StereoTargetEyeMask.None;
            eye.fieldOfView = 2f;
            eye.nearClipPlane = 0.001f;
            eye.farClipPlane = 1000f;
            return eye;
        }
    }

    public static void Tick()
    {
        if (!VRCanvases.Overlay)
            return;
        CreateVisuals();

        EventSystem system = EventSystem.current;
        if (system && system.currentInputModule is InputSystemUIInputModule module)
            VirtualGamepad.DisableMouse(module);

        bool menu = VRCanvases.MenuOpen && !VRScreenEffects.IsLoading && system && system.currentInputModule;
        if (menu)
        {
            TickMenu(system);
            return;
        }

        if (pointer != null)
            Cancel();
        laser.enabled = false;
        TickAimDot();
    }

    private static void TickMenu(EventSystem system)
    {
        if (pointer == null || pointerSystem != system)
        {
            pointer = new PointerEventData(system) { button = PointerEventData.InputButton.Left, pointerId = -1 };
            pointerSystem = system;
            pressed = false;
        }

        // Whichever hand last pulled a trigger does the pointing.
        if (!pressed)
        {
            if (VRInput.Off.Trigger.Pressed && VRInput.Off.Tracked)
                useOffHand = true;
            else if (VRInput.Main.Trigger.Pressed || !VRInput.Off.Tracked)
                useOffHand = false;
        }
        VRController hand = useOffHand ? VRInput.Off : VRInput.Main;
        Pose aim = VRRig.Aim(hand);
        Eye.transform.SetPositionAndRotation(aim.position, aim.rotation);
        Vector3 direction = aim.rotation * Vector3.forward;

        bool hit = hand.Tracked & Raycast(out RaycastResult result);
        pointer.position = EyeCenter;
        pointer.delta = Vector2.zero;
        pointer.pointerCurrentRaycast = result;
        GameObject hovered = hit ? result.gameObject : null;
        UpdateHover(system.currentInputModule, pointer, hovered);

        GameObject button = hovered ? ExecuteEvents.GetEventHandler<IPointerClickHandler>(hovered) : null;
        if (button != lastHovered && button)
            Haptics.Pulse(hand, 0.1f, 0.01f);
        lastHovered = button;

        if (hand.Trigger.Pressed && hit)
            Press(system, hand, hovered, direction);
        if (pressed)
            Drag(direction);
        if (pressed && !hand.Trigger.Held)
            Release(hovered);
        if (hit)
            Scroll(hovered);

        float length = hit ? result.distance : MaxLaser * VRRig.Scale;
        Vector3 end = aim.position + direction * length;
        laser.enabled = hand.Tracked;
        laser.widthMultiplier = 0.003f * VRRig.Scale;
        laser.SetPosition(0, aim.position + direction * (0.03f * VRRig.Scale));
        laser.SetPosition(1, end);
        ShowDot(hit, end, 0.45f, Color.white);
    }

    private static bool Raycast(out RaycastResult best)
    {
        best = default;
        var bestOrder = (int.MinValue, int.MinValue, int.MinValue);
        Ray ray = new(Eye.transform.position, Eye.transform.forward);

        foreach (Canvas panel in VRCanvases.All)
        {
            if (!panel || !panel.isActiveAndEnabled)
                continue;
            panel.GetComponentsInChildren(false, Raycasters);
            foreach (GraphicRaycaster raycaster in Raycasters)
            {
                if (!raycaster.isActiveAndEnabled || !raycaster.TryGetComponent(out Canvas canvas) || !canvas.isActiveAndEnabled)
                    continue;

                IList<Graphic> graphics = GraphicRegistry.GetRaycastableGraphicsForCanvas(canvas);
                int canvasOrder = canvas.overrideSorting ? canvas.sortingOrder : panel.sortingOrder;
                for (int i = 0; i < graphics.Count; i++)
                {
                    Graphic graphic = graphics[i];
                    var order = (canvasOrder, panel.sortingOrder, graphic.depth);
                    if (graphic.depth < 0 || graphic.canvasRenderer.cull || order.CompareTo(bestOrder) <= 0
                        || !RectTransformUtility.RectangleContainsScreenPoint(graphic.rectTransform, EyeCenter, Eye, graphic.raycastPadding)
                        || !graphic.Raycast(EyeCenter, Eye))
                        continue;

                    var plane = new Plane(graphic.transform.forward, graphic.transform.position);
                    if (!plane.Raycast(ray, out float distance))
                        continue;

                    bestOrder = order;
                    best = new RaycastResult
                    {
                        gameObject = graphic.gameObject,
                        module = raycaster,
                        distance = distance,
                        depth = graphic.depth,
                        sortingLayer = canvas.sortingLayerID,
                        sortingOrder = canvas.sortingOrder,
                        screenPosition = EyeCenter,
                        worldPosition = ray.GetPoint(distance),
                        worldNormal = -graphic.transform.forward
                    };
                }
            }
        }
        return best.gameObject;
    }

    private static void Press(EventSystem system, VRController hand, GameObject target, Vector3 direction)
    {
        pressed = true;
        pressDirection = direction;
        pointer.eligibleForClick = true;
        pointer.dragging = false;
        pointer.useDragThreshold = true;
        pointer.pressPosition = pointer.position;
        pointer.pointerPressRaycast = pointer.pointerCurrentRaycast;

        GameObject selectable = ExecuteEvents.GetEventHandler<ISelectHandler>(target);
        if (selectable != system.currentSelectedGameObject)
            system.SetSelectedGameObject(null, pointer);

        GameObject handler = ExecuteEvents.ExecuteHierarchy(target, pointer, ExecuteEvents.pointerDownHandler);
        if (!handler)
            handler = ExecuteEvents.GetEventHandler<IPointerClickHandler>(target);
        pointer.pointerPress = handler;
        pointer.rawPointerPress = target;
        pointer.clickCount = 1;
        pointer.clickTime = Time.unscaledTime;
        pointer.pointerDrag = ExecuteEvents.GetEventHandler<IDragHandler>(target);
        if (pointer.pointerDrag)
            ExecuteEvents.Execute(pointer.pointerDrag, pointer, ExecuteEvents.initializePotentialDrag);
        Haptics.Pulse(hand, 0.3f, 0.02f);
    }

    private static void Drag(Vector3 direction)
    {
        if (!pointer.pointerDrag)
            return;

        if (!pointer.dragging)
        {
            if (pointer.useDragThreshold && Vector3.Angle(pressDirection, direction) < DragAngle)
                return;
            ExecuteEvents.Execute(pointer.pointerDrag, pointer, ExecuteEvents.beginDragHandler);
            pointer.dragging = true;
        }

        if (pointer.pointerPress != pointer.pointerDrag)
        {
            // Dragging a list by one of its buttons shouldn't click the button.
            ExecuteEvents.Execute(pointer.pointerPress, pointer, ExecuteEvents.pointerUpHandler);
            pointer.eligibleForClick = false;
            pointer.pointerPress = null;
            pointer.rawPointerPress = null;
        }
        ExecuteEvents.Execute(pointer.pointerDrag, pointer, ExecuteEvents.dragHandler);
    }

    private static void Release(GameObject target)
    {
        pressed = false;
        GameObject clicked = target ? ExecuteEvents.GetEventHandler<IPointerClickHandler>(target) : null;
        if (pointer.pointerPress)
        {
            ExecuteEvents.Execute(pointer.pointerPress, pointer, ExecuteEvents.pointerUpHandler);
            if (pointer.eligibleForClick && pointer.pointerPress == clicked)
                ExecuteEvents.Execute(pointer.pointerPress, pointer, ExecuteEvents.pointerClickHandler);
        }
        if (pointer.dragging && pointer.pointerDrag)
        {
            if (target)
                ExecuteEvents.ExecuteHierarchy(target, pointer, ExecuteEvents.dropHandler);
            ExecuteEvents.Execute(pointer.pointerDrag, pointer, ExecuteEvents.endDragHandler);
        }
        ClearPress();
    }

    private static void ClearPress()
    {
        pointer.eligibleForClick = false;
        pointer.dragging = false;
        pointer.pointerPress = null;
        pointer.rawPointerPress = null;
        pointer.pointerDrag = null;
    }

    private static void Scroll(GameObject target)
    {
        float stick = VRInput.Right.Stick.y;
        if (Mathf.Abs(stick) < 0.2f)
            return;
        GameObject handler = ExecuteEvents.GetEventHandler<IScrollHandler>(target);
        if (!handler)
            return;
        float sensitivity = handler.TryGetComponent(out ScrollRect list) ? Mathf.Max(list.scrollSensitivity, 0.01f) : 50f;
        pointer.scrollDelta = new Vector2(0f, stick * ScrollSpeed / sensitivity * Time.unscaledDeltaTime);
        ExecuteEvents.Execute(handler, pointer, ExecuteEvents.scrollHandler);
        pointer.scrollDelta = Vector2.zero;
    }

    /// <summary>The menu closed mid-press, so let go without clicking anything.</summary>
    private static void Cancel()
    {
        if (pressed)
        {
            pressed = false;
            if (pointer.pointerPress)
                ExecuteEvents.Execute(pointer.pointerPress, pointer, ExecuteEvents.pointerUpHandler);
            if (pointer.dragging && pointer.pointerDrag)
                ExecuteEvents.Execute(pointer.pointerDrag, pointer, ExecuteEvents.endDragHandler);
            ClearPress();
        }
        if (pointerSystem && pointerSystem.currentInputModule)
            UpdateHover(pointerSystem.currentInputModule, pointer, null);
        pointer = null;
        lastHovered = null;
    }

    /// <summary>Stands in for PEAK's crosshair, which marks the middle of the screen rather than where the hand points.</summary>
    private static void TickAimDot()
    {
        Character character = Character.localCharacter;
        if (!character || !VRAim.Available || VRCanvases.WheelOpen || VRScreenEffects.IsLoading)
        {
            ShowDot(false, default, 0f, default);
            return;
        }

        Item item = character.data.currentItem;
        bool pointingAtSomething = VRInteraction.Pointing && Interaction.instance && Interaction.instance.bestInteractable != null;
        bool aiming = item && (item.UIData.isShootable || item.GetComponent<Constructable>() || item.GetComponent<RopeTier>());
        bool pinging = character.input.pingWasPressed;
        if (!pointingAtSomething && !aiming && !pinging)
        {
            ShowDot(false, default, 0f, default);
            return;
        }

        Ray ray = VRAim.Ray;
        Vector3 end = Physics.Raycast(ray, out RaycastHit hit, AimRange, HelperFunctions.AllPhysicalExceptCharacter, QueryTriggerInteraction.Ignore)
            ? hit.point : ray.GetPoint(AimRange);
        Color color = GUIManager.instance ? (pointingAtSomething ? GUIManager.instance.reticleColorHighlight : GUIManager.instance.reticleColorDefault) : Color.white;
        color.a = 0.9f;
        ShowDot(true, end, 0.35f, color);
    }

    /// <param name="degrees">How big the dot looks, whatever the distance.</param>
    private static void ShowDot(bool show, Vector3 position, float degrees, Color color)
    {
        VRShapes.Tint(dot, show ? color : Color.clear);
        if (!show)
            return;
        Vector3 away = position - VRRig.Head;
        if (away.sqrMagnitude < 0.0001f)
            return;
        dot.transform.SetPositionAndRotation(position, Quaternion.LookRotation(away));
        dot.transform.localScale = Vector3.one * (away.magnitude * Mathf.Tan(degrees * Mathf.Deg2Rad));
    }

    private static void CreateVisuals()
    {
        if (laser && dot)
            return;
        var line = new GameObject("PeakVR Laser") { layer = VRCanvases.Layer };
        UnityEngine.Object.DontDestroyOnLoad(line);
        laser = line.AddComponent<LineRenderer>();
        laser.sharedMaterial = VRShapes.CreateMaterial();
        laser.positionCount = 2;
        laser.useWorldSpace = true;
        laser.startColor = new Color(1f, 1f, 1f, 0.9f);
        laser.endColor = new Color(1f, 1f, 1f, 0.35f);
        laser.sortingOrder = 32000;
        laser.enabled = false;
        dot = VRShapes.Create("PeakVR Dot", VRShapes.Disc(24), null, VRCanvases.Layer, 32001);
        UnityEngine.Object.DontDestroyOnLoad(dot.gameObject);
    }
}
