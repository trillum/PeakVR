using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.XR;

namespace PeakVR.XR;

public struct ButtonState
{
    public bool Held { get; private set; }
    public bool Pressed { get; private set; }
    public bool Released { get; private set; }

    public void Set(bool held)
    {
        Pressed = held && !Held;
        Released = !held && Held;
        Held = held;
    }
}

/// <summary>One motion controller. Poses are in tracking space, in metres.</summary>
public sealed class VRController
{
    private static readonly InputFeatureUsage<Vector3> PointerPosition = new("PointerPosition");
    private static readonly InputFeatureUsage<Quaternion> PointerRotation = new("PointerRotation");
    // Where a relaxed index finger points when the runtime doesn't report an aim pose.
    private static readonly Quaternion GripToAim = Quaternion.Euler(60f, 0f, 0f);

    private const int HistoryLength = 24;
    private const int VelocitySamples = 6;
    /// <summary>People open their hand a moment after the fastest part of a throw.</summary>
    private const float ThrowMemory = 0.09f;
    /// <summary>Long enough to smooth out tracking noise, short enough not to blunt a flick of the wrist.</summary>
    private const float ThrowWindow = 0.03f;

    private readonly Vector3[] history = new Vector3[HistoryLength];
    private readonly Quaternion[] historyRotations = new Quaternion[HistoryLength];
    private readonly float[] historyTimes = new float[HistoryLength];
    private int historyCount;

    public readonly XRNode Node;

    public bool Tracked;
    public bool HasMenuButton;
    public Vector3 Position;
    public Quaternion Rotation = Quaternion.identity;
    public Vector3 AimPosition;
    public Quaternion AimRotation = Quaternion.identity;
    public Vector2 Stick;
    /// <summary>How far each is squeezed, from 0 to 1.</summary>
    public float TriggerAmount, GripAmount;
    public ButtonState Trigger;
    public ButtonState Grip;
    public ButtonState Primary;
    public ButtonState Secondary;
    public ButtonState StickClick;
    public ButtonState Menu;

    public bool IsLeft => Node == XRNode.LeftHand;

    public VRController(XRNode node) => Node = node;

    /// <summary>Hand speed in metres per second, averaged over the last few frames so a throw isn't one noisy sample.</summary>
    public Vector3 Velocity
    {
        get
        {
            if (historyCount < 2)
                return Vector3.zero;
            int count = Mathf.Min(historyCount, VelocitySamples);
            int newest = (historyCount - 1) % HistoryLength;
            int oldest = (historyCount - count) % HistoryLength;
            float time = historyTimes[newest] - historyTimes[oldest];
            return time > 0.001f ? (history[newest] - history[oldest]) / time : Vector3.zero;
        }
    }

    /// <summary>How the hand was moving at the height of a throw, in metres and radians per second.</summary>
    public void GetThrow(out Vector3 velocity, out Vector3 spin)
    {
        velocity = spin = Vector3.zero;
        int oldest = Mathf.Max(historyCount - HistoryLength, 0);
        float fastest = -1f;
        for (int end = historyCount - 1; end > oldest; end--)
        {
            if (Time.unscaledTime - historyTimes[end % HistoryLength] > ThrowMemory && fastest >= 0f)
                return;
            int start = end - 1;
            while (start > oldest && historyTimes[end % HistoryLength] - historyTimes[start % HistoryLength] < ThrowWindow)
                start--;
            float time = historyTimes[end % HistoryLength] - historyTimes[start % HistoryLength];
            if (time < 0.001f)
                continue;
            Vector3 candidate = (history[end % HistoryLength] - history[start % HistoryLength]) / time;
            if (candidate.sqrMagnitude <= fastest)
                continue;
            fastest = candidate.sqrMagnitude;
            velocity = candidate;
            Quaternion turned = historyRotations[end % HistoryLength] * Quaternion.Inverse(historyRotations[start % HistoryLength]);
            turned.ToAngleAxis(out float angle, out Vector3 axis);
            if (angle > 180f)
                angle -= 360f;
            spin = Mathf.Abs(angle) > 0.01f ? axis * (angle * Mathf.Deg2Rad / time) : Vector3.zero;
        }
    }

    public void PollPose()
    {
        InputDevice device = InputDevices.GetDeviceAtXRNode(Node);
        // A lost controller keeps its last pose, so a hold doesn't fling the player when tracking drops out.
        Tracked = device.isValid
                  && device.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 position)
                  && device.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion rotation)
                  && IsUsable(rotation)
                  && (!device.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked) || tracked)
                  && Store(position, rotation);
        if (!Tracked)
            return;

        if (device.TryGetFeatureValue(PointerPosition, out Vector3 aimPosition)
            && device.TryGetFeatureValue(PointerRotation, out Quaternion aimRotation)
            && IsUsable(aimRotation))
        {
            AimPosition = aimPosition + VRInput.FloorLift;
            AimRotation = aimRotation;
        }
        else
        {
            AimPosition = Position;
            AimRotation = Rotation * GripToAim;
        }
    }

    private bool Store(Vector3 position, Quaternion rotation)
    {
        Position = position + VRInput.FloorLift;
        Rotation = rotation;
        return true;
    }

    /// <summary>Runtimes report an all-zero rotation before they have a real one.</summary>
    internal static bool IsUsable(Quaternion q) => q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w > 0.5f;

    public void PollButtons()
    {
        InputDevice device = InputDevices.GetDeviceAtXRNode(Node);
        Stick = device.isValid && device.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 stick) ? stick : Vector2.zero;
        TriggerAmount = ReadAnalog(device, CommonUsages.trigger, CommonUsages.triggerButton);
        GripAmount = ReadAnalog(device, CommonUsages.grip, CommonUsages.gripButton);
        Trigger.Set(IsPulled(TriggerAmount, Trigger.Held));
        Grip.Set(IsPulled(GripAmount, Grip.Held));
        Primary.Set(Read(device, CommonUsages.primaryButton));
        Secondary.Set(Read(device, CommonUsages.secondaryButton));
        StickClick.Set(Read(device, CommonUsages.primary2DAxisClick));
        HasMenuButton = device.isValid && device.TryGetFeatureValue(CommonUsages.menuButton, out bool menu);
        Menu.Set(HasMenuButton && Read(device, CommonUsages.menuButton));

        if (!Tracked)
        {
            historyCount = 0;
            return;
        }

        history[historyCount % HistoryLength] = Position;
        historyRotations[historyCount % HistoryLength] = Rotation;
        historyTimes[historyCount % HistoryLength] = Time.unscaledTime;
        historyCount++;
    }

    private static bool Read(InputDevice device, InputFeatureUsage<bool> usage) =>
        device.isValid && device.TryGetFeatureValue(usage, out bool value) && value;

    private static float ReadAnalog(InputDevice device, InputFeatureUsage<float> axis, InputFeatureUsage<bool> button)
    {
        if (device.isValid && device.TryGetFeatureValue(axis, out float value))
            return Mathf.Clamp01(value);
        return Read(device, button) ? 1f : 0f;
    }

    private static bool IsPulled(float amount, bool held) => amount > (held ? 0.35f : 0.6f);
}

/// <summary>Headset and controller state for the current frame.</summary>
public static class VRInput
{
    public static readonly VRController Left = new(XRNode.LeftHand);
    public static readonly VRController Right = new(XRNode.RightHand);

    private static int buttonFrame = -1;
    private static float headLostFloorFor;

    /// <summary>Raises everything when the headset measures height from the head instead of the floor.</summary>
    public static Vector3 FloorLift { get; private set; }

    public static bool HeadTracked { get; private set; }
    public static Vector3 HeadPosition { get; private set; }
    public static Quaternion HeadRotation { get; private set; } = Quaternion.identity;

    /// <summary>The hand that holds items and points at things.</summary>
    public static VRController Main => VRSettings.MainHand.Value == HandChoice.Left ? Left : Right;
    public static VRController Off => VRSettings.MainHand.Value == HandChoice.Left ? Right : Left;

    public static VRController Get(int hand) => hand == 0 ? Left : Right;

    public static void PollPoses()
    {
        InputDevice head = InputDevices.GetDeviceAtXRNode(XRNode.CenterEye);
        if (head.isValid
            && head.TryGetFeatureValue(CommonUsages.centerEyePosition, out Vector3 position)
            && head.TryGetFeatureValue(CommonUsages.centerEyeRotation, out Quaternion rotation)
            && VRController.IsUsable(rotation))
        {
            HeadTracked = true;
            HeadPosition = position + FloorLift;
            HeadRotation = rotation;
        }
        else
        {
            HeadTracked = false;
        }

        Left.PollPose();
        Right.PollPose();
    }

    /// <summary>Reads the buttons once per frame, however often it's called.</summary>
    public static bool PollButtons()
    {
        if (buttonFrame == Time.frameCount)
            return false;

        buttonFrame = Time.frameCount;
        PollPoses();
        FindFloor();
        Left.PollButtons();
        Right.PollButtons();
        return true;
    }

    /// <summary>
    /// A head that stays at ankle height belongs to a headset with no floor set up, not to someone lying down for this long.
    /// </summary>
    private static void FindFloor()
    {
        bool onFloor = HeadTracked && HeadPosition.y < 0.5f;
        headLostFloorFor = onFloor ? headLostFloorFor + Time.unscaledDeltaTime : 0f;
        if (headLostFloorFor < 2f)
            return;
        FloorLift += Vector3.up * (Game.VRRig.DefaultEyeHeight - HeadPosition.y);
        headLostFloorFor = 0f;
        Plugin.Log.LogInfo($"No floor level from the headset, so assuming the player is standing ({FloorLift.y:0.00} m).");
    }

    public static string Describe()
    {
        var devices = new List<InputDevice>();
        InputDevices.GetDevices(devices);
        return string.Join("\n", devices.Select(d =>
        {
            var usages = new List<InputFeatureUsage>();
            d.TryGetFeatureUsages(usages);
            return $"{d.name} ({d.characteristics}): {string.Join(", ", usages.Select(u => u.name))}";
        }));
    }
}
