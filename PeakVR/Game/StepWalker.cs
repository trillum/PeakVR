using UnityEngine;

namespace PeakVR.Game;

/// <summary>
/// Walks the scout after a player who is walking around their room, by pushing PEAK's own movement the way a thumbstick
/// would. That gives it legs, collisions and weight, and friends see it walk too. Also works out how much of the scout's
/// movement came from that, because the player has already made those steps themselves and the view mustn't add them again.
/// Everything is flat and in the world.
/// </summary>
public sealed class StepWalker
{
    /// <summary>What PEAK leaves of a scout's speed after each physics step.</summary>
    private const float Glide = 0.85f;
    // Metres and metres a second.
    private const float CloseEnough = 0.03f;
    private const float StandingStill = 0.15f;
    private const float SlowestStep = 0.3f;
    /// <summary>How much of the remaining distance to make up each second, on top of keeping pace with the player.</summary>
    private const float CatchUp = 4f;

    // How fast the scout is being pushed right now, building up and dying down the way its real speed does.
    private Vector3 walkSpeed, totalSpeed;
    private float grip = 1f;

    public bool Walking { get; private set; }

    /// <summary>What to add to the stick, from 0 to 1.</summary>
    public Vector3 Push { get; private set; }

    public void Restart()
    {
        Stop();
        walkSpeed = totalSpeed = Vector3.zero;
        grip = 1f;
    }

    public void Stop()
    {
        Walking = false;
        Push = Vector3.zero;
    }

    /// <summary>Decides where to walk next.</summary>
    /// <param name="offset">From the scout to the player.</param>
    /// <param name="headVelocity">How fast the player is really walking.</param>
    /// <param name="slack">How far the player can lean before the scout takes a step.</param>
    /// <param name="pace">How fast a fully pushed stick would move the scout.</param>
    /// <param name="scale">World units per metre.</param>
    public Vector3 Follow(Vector3 offset, Vector3 headVelocity, float slack, float pace, float scale)
    {
        float distance = offset.magnitude;
        bool arrived = distance < CloseEnough * scale && headVelocity.magnitude < StandingStill * scale;
        Walking = pace > 0.01f && (Walking ? !arrived : distance > slack * scale);
        if (!Walking)
        {
            Push = Vector3.zero;
            return Push;
        }

        Vector3 velocity = headVelocity + offset * CatchUp;
        // Turning round halfway through a step mustn't send the scout further away first.
        if (Vector3.Dot(velocity, offset) < 0f)
            velocity = offset * CatchUp;
        float speed = Mathf.Max(velocity.magnitude, SlowestStep * scale);
        Push = velocity.normalized * Mathf.Min(speed / (pace * grip), 1f);
        return Push;
    }

    /// <summary>Replaces the last push, because something is in the way.</summary>
    public Vector3 Redirect(Vector3 push) => Push = push;

    /// <summary>Call for every physics step, before it happens.</summary>
    /// <param name="total">The push PEAK is really using, stick included.</param>
    public void Advance(Vector3 total)
    {
        walkSpeed = walkSpeed * Glide + Push * (1f - Glide);
        totalSpeed = totalSpeed * Glide + total * (1f - Glide);
    }

    /// <summary>Call after every physics step. Returns how much of the move was the player's own steps.</summary>
    public Vector3 Credit(Vector3 moved, float pace, float dt)
    {
        float walk = walkSpeed.magnitude, all = totalSpeed.magnitude;
        if (walk < 0.003f || all < 0.003f || dt <= 0f)
            return Vector3.zero;

        Vector3 direction = totalSpeed / all;
        float along = Vector3.Dot(moved, direction);
        // Mud, slopes and heavy bags slow scouts down, so push harder until it really keeps up.
        if (all > 0.05f && pace > 0.01f)
            grip = Mathf.Lerp(grip, Mathf.Clamp(along / (pace * all * dt), 0.4f, 1.3f), 0.05f);

        float stick = (totalSpeed - walkSpeed).magnitude;
        Vector3 credit = walkSpeed * (along / all) + (moved - direction * along) * (walk / (walk + stick));
        // Anything faster is a fall or a shove, which the player should feel.
        return Vector3.ClampMagnitude(credit, pace * 1.5f * dt);
    }
}
