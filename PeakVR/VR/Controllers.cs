using System.Collections.Generic;
using UnityEngine.XR;

namespace PeakVR.XR;

public class Controllers
{
    public static InputDevice leftDevice;
    public static InputDevice rightDevice;
    private static bool _initialized;

    public static void Init()
    {
        Refresh();
        if (_initialized)
        {
            return;
        }

        InputDevices.deviceConnected += OnDeviceConnected;
        _initialized = true;
    }

    public static void Refresh()
    {
        TryInitialize();
    }

    static void TryInitialize()
    {
        var devices = new List<InputDevice>();

        // Left
        InputDevices.GetDevicesWithCharacteristics(
            InputDeviceCharacteristics.Left |
            InputDeviceCharacteristics.Controller,
            devices);

        if (devices.Count > 0)
            leftDevice = devices[0];
        else
            leftDevice = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);

        devices.Clear();

        // Right
        InputDevices.GetDevicesWithCharacteristics(
            InputDeviceCharacteristics.Right |
            InputDeviceCharacteristics.Controller,
            devices);

        if (devices.Count > 0)
            rightDevice = devices[0];
        else
            rightDevice = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
    }

    static void OnDeviceConnected(InputDevice device)
    {
        TryInitialize();
    }
}
