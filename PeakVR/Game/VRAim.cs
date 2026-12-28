using PeakVR.XR;
using UnityEngine;

namespace PeakVR.Game;

/// <summary>
/// PEAK aims everything through the middle of the screen. For the length of one call, this puts the game's camera
/// at the player's hand, so ropes, darts, pitons and pickups go where the hand points instead of where the head does.
/// </summary>
public static class VRAim
{
    private static int depth;
    private static Vector3 cameraPosition;
    private static Quaternion cameraRotation;

    /// <summary>The hand with something in it, or the main one, unless it's busy holding onto a mountain.</summary>
    public static VRController Controller
    {
        get
        {
            int hand = VRItems.UseHand;
            bool busy = VRClimber.IsHolding(hand) || !VRInput.Get(hand).Tracked;
            bool otherFree = !VRClimber.IsHolding(1 - hand) && VRInput.Get(1 - hand).Tracked;
            return VRInput.Get(busy && otherFree ? 1 - hand : hand);
        }
    }

    public static bool Available => VRSession.Running && VRRig.InBody && MainCamera.instance && Controller.Tracked;

    public static Pose Pose => VRRig.Aim(Controller);

    public static Ray Ray => new(Pose.position, Pose.rotation * Vector3.forward);

    public static bool Begin()
    {
        if (depth == 0)
        {
            if (!Available)
                return false;
            Transform camera = MainCamera.instance.transform;
            camera.GetPositionAndRotation(out cameraPosition, out cameraRotation);
            Pose aim = Pose;
            camera.SetPositionAndRotation(aim.position, aim.rotation);
        }
        depth++;
        return true;
    }

    public static void End()
    {
        if (--depth == 0 && MainCamera.instance)
            MainCamera.instance.transform.SetPositionAndRotation(cameraPosition, cameraRotation);
    }
}
