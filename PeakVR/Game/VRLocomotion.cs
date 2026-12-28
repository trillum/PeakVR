using PeakVR.UI;
using PeakVR.XR;
using UnityEngine;

namespace PeakVR.Game;

/// <summary>Turning, running, physical crouching and jumping, and picking what's in hand.</summary>
public static class VRLocomotion
{
    // Fractions of standing eye height. The gap between them stops the scout from flickering between the two.
    private const float CrouchBelow = 0.72f;
    private const float StandAbove = 0.8f;
    private const float JumpRise = 0.07f;
    private const float JumpSpeed = 0.7f;

    private static bool snapReady = true;
    private static bool slotReady = true;
    private static float lastHeadHeight;
    private static float headRiseSpeed;
    private static float sinceJump = 10f;
    private static bool sprinting;
    private static float notForwardFor;

    public static bool CrouchedForReal { get; private set; }

    /// <summary>1 right after a snap turn, fading to 0. The vignette blinks with it.</summary>
    public static float SnapBlink { get; private set; }

    public static float SmoothTurnAmount { get; private set; }

    public static void UpdateTurning()
    {
        SnapBlink = Mathf.MoveTowards(SnapBlink, 0f, Time.unscaledDeltaTime * 5f);
        SmoothTurnAmount = 0f;
        float stick = VRInput.Right.Stick.x;
        if (VRCanvases.WheelOpen || VRCanvases.MenuOpen || VRRig.Spectating)
            return;
        // Clicking a stick nearly always tips it over a little, and pinging shouldn't spin the player round.
        if (VRInput.Right.StickClick.Held)
        {
            snapReady = slotReady = false;
            return;
        }

        switch (VRSettings.Turning.Value)
        {
            case TurnStyle.Snap:
                if (Mathf.Abs(stick) < 0.4f)
                {
                    snapReady = true;
                }
                else if (snapReady && Mathf.Abs(stick) > 0.7f && Mathf.Abs(stick) > Mathf.Abs(VRInput.Right.Stick.y))
                {
                    snapReady = false;
                    SnapBlink = 1f;
                    VRRig.Turn(Mathf.Sign(stick) * VRSettings.SnapAngle.Value);
                }
                break;
            case TurnStyle.Smooth:
                float amount = Mathf.InverseLerp(0.2f, 1f, Mathf.Abs(stick));
                SmoothTurnAmount = amount;
                VRRig.Turn(Mathf.Sign(stick) * amount * VRSettings.TurnSpeed.Value * Time.unscaledDeltaTime);
                break;
        }
    }

    /// <summary>Adds what the player's body is doing to what their thumbs are doing.</summary>
    public static void ApplyTo(Character character, CharacterInput input)
    {
        TrackHead();

        // On the wall the same button leaps, which has nothing to do with jumping for real.
        if (!VRSettings.ButtonJump && !VRClimber.ControlsView)
            input.jumpWasPressed = input.jumpIsPressed = false;
        if (!VRSettings.ButtonCrouch)
            input.crouchToggleWasPressed = input.crouchWasPressed = false;

        bool wasCrouched = CrouchedForReal;
        CrouchedForReal = VRSettings.PhysicalCrouch && IsCrouched();
        if (CrouchedForReal)
        {
            input.crouchIsPressed = true;
            input.crouchToggleWasPressed = false;
        }
        else if (wasCrouched)
        {
            // Standing up for real always means standing up, even if the button started the crouch.
            character.refs.movement.crouchToggleEnabled = false;
        }

        if (VRSettings.PhysicalJump && JumpedForReal(character))
            input.jumpWasPressed = true;

        if (!Run(character, input))
            SteerByHand(character, input);
        SwitchSlots(character, input);

        // Raise the off hand to your mouth like a walkie-talkie. Only matters with push-to-talk on.
        Vector3 mouth = VRInput.HeadPosition + VRInput.HeadRotation * new Vector3(0f, -0.1f, 0.08f);
        // Not while that hand is only bringing a snack.
        if (VRInput.Off.Tracked && !VRItems.IsIn(VRInput.Off.IsLeft ? 0 : 1) && (VRInput.Off.Position - mouth).sqrMagnitude < 0.2f * 0.2f)
            input.pushToTalkPressed = true;
    }

    private static void TrackHead()
    {
        float dt = Mathf.Max(Time.unscaledDeltaTime, 0.001f);
        float height = VRRig.HeadHeight;
        headRiseSpeed = Mathf.Lerp(headRiseSpeed, (height - lastHeadHeight) / dt, Utils.Smooth(30f, dt));
        lastHeadHeight = height;
        sinceJump += dt;
    }

    private static bool IsCrouched()
    {
        float ratio = VRRig.HeadHeight / VRRig.EyeHeight;
        return ratio < (CrouchedForReal ? StandAbove : CrouchBelow);
    }

    private static bool JumpedForReal(Character character)
    {
        // Rising above standing height is what separates a jump from standing up quickly out of a crouch.
        bool jumping = VRRig.HeadHeight > VRRig.EyeHeight + JumpRise && headRiseSpeed > JumpSpeed;
        if (!jumping || sinceJump < 0.6f || !character.data.isGrounded)
            return false;
        sinceJump = 0f;
        return true;
    }

    /// <summary>
    /// One click of the stick runs until the player stops, so nobody has to hold it down while pushing it. Swinging the
    /// arms runs too, straight ahead if the stick isn't being used.
    /// </summary>
    /// <returns>True when the arms alone are moving the player.</returns>
    private static bool Run(Character character, CharacterInput input)
    {
        // PEAK uses the sprint button for leaping along walls.
        if (character.data.isClimbingAnything || VRClimber.ControlsView)
        {
            sprinting = false;
            RunGesture.Stop();
            return false;
        }

        bool clicked = input.sprintWasPressed || input.sprintToggleWasPressed;
        input.sprintWasPressed = input.sprintToggleWasPressed = input.sprintIsPressed = input.sprintToggleIsPressed = false;
        if (clicked && VRSettings.ButtonRun)
            sprinting = !sprinting;
        notForwardFor = input.movementInput.y > 0.1f ? 0f : notForwardFor + Time.deltaTime;
        if (notForwardFor > 0.25f || !VRSettings.ButtonRun)
            sprinting = false;

        bool handsFree = !VRClimber.IsHolding(0) && !VRClimber.IsHolding(1) && VRBackpack.Hand < 0 && !VRCanvases.WheelOpen
                         && !VRInput.Left.Trigger.Held && !VRInput.Right.Trigger.Held;
        bool walking = input.movementInput.magnitude > 0.2f;
        RunGesture.Tick(VRSettings.ArmsRun && handsFree && !CrouchedForReal, walking);

        bool byArms = RunGesture.Running && !walking;
        if (byArms)
            input.movementInput = Vector2.up;
        input.sprintIsPressed = sprinting || RunGesture.Running;
        return byArms;
    }

    private static void SteerByHand(Character character, CharacterInput input)
    {
        if (VRSettings.MoveDirection.Value != MoveDirection.Hand || input.movementInput == Vector2.zero || !VRInput.Left.Tracked)
            return;

        Vector3 pointing = (VRRig.Aim(VRInput.Left).rotation * Vector3.forward).Flat();
        Vector3 looking = character.data.lookDirection_Flat;
        if (pointing.sqrMagnitude < 0.05f)
            return;

        // PEAK walks relative to the view, so turn the stick by the angle between view and hand.
        float angle = Vector3.SignedAngle(looking, pointing, Vector3.up);
        input.movementInput = Quaternion.Euler(0f, 0f, -angle) * input.movementInput;
    }

    private static void SwitchSlots(Character character, CharacterInput input)
    {
        float stick = VRInput.Right.Stick.y;
        bool vertical = Mathf.Abs(stick) > Mathf.Abs(VRInput.Right.Stick.x);
        Item item = character.data.currentItem;

        // Binoculars zoom, guidebook pages and so on use the same stick while they're in use.
        if (item != null && VRItems.WantsScroll(item))
        {
            bool up = vertical && stick > 0.6f;
            bool down = vertical && stick < -0.6f;
            input.scrollForwardIsPressed |= up;
            input.scrollBackwardIsPressed |= down;
            input.scrollForwardWasPressed |= up && slotReady;
            input.scrollBackwardWasPressed |= down && slotReady;
            slotReady = !up && !down;
            return;
        }

        if (Mathf.Abs(stick) < 0.4f)
        {
            slotReady = true;
        }
        else if (VRSettings.StickSwitches && slotReady && vertical && Mathf.Abs(stick) > 0.7f && !input.itemSwitchBlocked)
        {
            slotReady = false;
            if (stick > 0f)
                input.selectSlotForwardWasPressed = true;
            else
                input.unselectSlotWasPressed = true;
        }
    }
}
