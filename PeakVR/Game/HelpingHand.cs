using PeakVR.XR;
using UnityEngine;

namespace PeakVR.Game;

/// <summary>
/// Pulling friends up. PEAK plays a reaching animation for this; here it's the player's own hand. Hold it out with its
/// trigger pulled, and anyone PEAK would let you help gets pulled towards you.
/// </summary>
public static class HelpingHand
{
    // Shares of the player's arm length. An arm bent at the elbow is about 0.75.
    private const float HoldOut = 0.78f;
    private const float KeepOut = 0.62f;
    // Degrees from hanging straight down.
    private const float RaiseAbove = 32f;
    private const float KeepAbove = 24f;

    private static readonly bool[] Out = new bool[2];
    private static int lastFrame = -10;

    /// <summary>True while a hand is held out to help someone. Opening a menu lets go.</summary>
    public static bool Reaching => (Out[0] || Out[1]) && Time.frameCount - lastFrame <= 2;

    public static void ApplyTo(Character character, CharacterInput input)
    {
        lastFrame = Time.frameCount;
        CharacterData data = character.data;
        CharacterItems items = character.refs.items;
        Item item = data.currentItem;
        bool climbing = data.isClimbingAnything || data.currentClimbHandle || VRClimber.ControlsView;
        // One of PEAK's run options turns helping into kicking, and nobody kicks with their hands.
        bool kicking = character.refs.grabbing.isKickMode;

        for (int hand = 0; hand < 2; hand++)
        {
            VRController controller = VRInput.Get(hand);
            bool main = controller == VRInput.Main;
            // The main trigger uses pitons, and climbs in thumbstick mode. With an item in one hand, that hand's trigger
            // uses it, and the other one has some items' second use.
            bool free = item ? !VRItems.IsIn(hand) && !item.CanUseSecondary()
                : !main || (!items.climbingSpikeSelected && VRSettings.HandClimbing);
            Out[hand] = free && !climbing && !kicking && controller.Tracked && controller.Trigger.Held
                        && VRBackpack.Hand != hand && character.CanDoInput() && IsHeldOut(hand, Out[hand]);
            if (Out[hand] && data.grabFriendDistance < 5f && Time.frameCount % 10 == 0)
                Haptics.Pulse(controller, 0.35f, 0.03f);
        }

        // Without this, the trigger alone would start PEAK's reaching.
        if (!item && !kicking && !climbing && !items.climbingSpikeSelected)
            input.useSecondaryIsPressed = input.useSecondaryWasPressed = input.useSecondaryWasReleased = false;
    }

    private static bool IsHeldOut(int hand, bool was)
    {
        Vector3 arm = VRRig.HandPosition(hand) - VRBody.Shoulder(hand);
        return arm.magnitude > VRBody.ArmLength * (was ? KeepOut : HoldOut)
               && Vector3.Angle(arm, Vector3.down) > (was ? KeepAbove : RaiseAbove);
    }
}
