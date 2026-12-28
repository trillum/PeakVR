using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using UnityEngine;

namespace PeakVR;

public static class Utils
{
    private const uint InformationIcon = 0x40;
    private const uint BringToFront = 0x10000;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBox(IntPtr window, string text, string caption, uint type);

    /// <summary>Shows a Windows message box without freezing the game behind it.</summary>
    /// <param name="closed">Called from another thread once the player has answered.</param>
    public static void ShowMessage(string text, Action closed = null) =>
        Task.Run(() =>
        {
            MessageBox(IntPtr.Zero, text, PluginInfo.PluginName, InformationIcon | BringToFront);
            closed?.Invoke();
        });

    public static Vector3 Flat(this Vector3 v) => new(v.x, 0f, v.z);

    public static Vector3 WithY(this Vector3 v, float y) => new(v.x, y, v.z);

    /// <summary>Blend factor for smoothing that behaves the same at every frame rate.</summary>
    public static float Smooth(float rate, float deltaTime) => 1f - Mathf.Exp(-rate * deltaTime);

    public static float SmoothStep01(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }
}
