using PeakVR.XR;
using UnityEngine;

namespace PeakVR.Game;

/// <summary>
/// Notices when the player pumps their arms as if running. One arm has to go up and forward while the other goes down
/// and back, a few times in a row, so waving, throwing and climbing don't set it off near a cliff.
/// </summary>
public static class RunGesture
{
    /// <summary>How much faster one hand has to move than the other, in metres per second. Strolling is about 1, jogging 1.5.</summary>
    private const float SwingSpeed = 1.15f;
    /// <summary>Both arms have to join in.</summary>
    private const float LeastSpeed = 0.3f;
    private const float QuickestSwing = 0.1f;
    private const float SlowestSwing = 0.65f;
    private const float StopAfter = 0.5f;
    private const int SwingsToStart = 3;
    /// <summary>Someone who's already walking clearly means to go somewhere.</summary>
    private const int SwingsWhileWalking = 2;

    private static int side;
    private static int swings;
    private static float lastSwing;

    public static bool Running { get; private set; }

    public static void Tick(bool allowed, bool walking)
    {
        VRController left = VRInput.Left, right = VRInput.Right;
        if (!allowed || !left.Tracked || !right.Tracked)
        {
            Stop();
            return;
        }

        float now = Time.unscaledTime;
        Vector3 forward = Quaternion.Inverse(VRRig.Rotation) * VRBody.Rotation * Vector3.forward;
        Vector3 swing = Vector3.up * 0.8f + forward * 0.6f;
        float leftSpeed = Vector3.Dot(left.Velocity, swing), rightSpeed = Vector3.Dot(right.Velocity, swing);
        bool opposite = leftSpeed * rightSpeed < 0f && Mathf.Min(Mathf.Abs(leftSpeed), Mathf.Abs(rightSpeed)) > LeastSpeed;
        int ahead = opposite && Mathf.Abs(leftSpeed - rightSpeed) > SwingSpeed ? (leftSpeed > rightSpeed ? 1 : -1) : 0;

        if (ahead != 0 && ahead != side)
        {
            float gap = now - lastSwing;
            swings = gap is > QuickestSwing and < SlowestSwing ? swings + 1 : 1;
            side = ahead;
            lastSwing = now;
        }

        if (now - lastSwing > (Running ? StopAfter : SlowestSwing))
            Stop();
        else if (swings >= (walking ? SwingsWhileWalking : SwingsToStart))
            Running = true;
    }

    public static void Stop()
    {
        Running = false;
        swings = side = 0;
    }
}
