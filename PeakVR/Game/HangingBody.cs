using UnityEngine;

namespace PeakVR.Game;

/// <summary>What a climber is hanging from at the moment.</summary>
public struct Hang
{
    /// <summary>How far the hands have just pulled the body.</summary>
    public Vector3 Pull;
    public int Hands;
    /// <summary>Feet on the ground, so nothing hangs.</summary>
    public bool Standing;
    /// <summary>Free to swing: one hand on rock, or anything on a rope, a vine or a piton.</summary>
    public bool Swings;
    /// <summary>Rope between the hands and whatever holds it up.</summary>
    public float Rope;
    /// <summary>Anything else pushing the body around, as an acceleration.</summary>
    public Vector3 Push;
    /// <summary>How much the scout is carrying, from 0 to 1.</summary>
    public float Load;
    /// <summary>How much of all this the player wants to feel, from 0 to 1.</summary>
    public float Weight;
    /// <summary>World units per metre.</summary>
    public float Scale;
}

/// <summary>
/// Gives a climbing player a body with weight. Their hands are fixed to the rock, and their arms pull the body along like
/// strong springs: it takes a moment to get going, carries on when the arms stop, sinks when one hand lets go, and swings
/// from whatever it's hanging on. On a rope it's a pendulum as long as the rope.
/// </summary>
public sealed class HangingBody
{
    private const float Gravity = 9.81f;
    /// <summary>From the hands to the middle of a hanging body, in metres.</summary>
    public const float ArmLength = 1.1f;
    // How fast the arms can get the body moving. Gravity makes it hang lower the weaker they are.
    private const float TwoArms = 15f, OneArm = 10.5f, Standing = 30f;
    private const float TwoArmsDamping = 0.8f, OneArmDamping = 0.6f;
    /// <summary>How much a full load weakens the arms.</summary>
    private const float LoadShare = 0.3f;
    /// <summary>How much of a steady pull the body keeps up with straight away.</summary>
    private const float KeepUp = 0.5f;
    private const float MostLag = 0.3f;
    // How much of the body's speed goes into the swing when the arms start and stop pulling.
    private const float StartShare = 0.2f, StopShare = 0.5f;
    private const float ArmDrag = 0.5f, RopeDrag = 0.12f;
    /// <summary>As a share of the pendulum. Any further and the rope would be nearly level.</summary>
    private const float MostSwing = 0.82f;
    private const float LongestStep = 1f / 120f;

    private Vector3 lag, lagVelocity;
    private Vector3 swing, swingVelocity;
    private float length = ArmLength;

    /// <summary>How far the body is from where the hands alone would put it.</summary>
    public Vector3 Offset => lag + swing + Vector3.up * Lift(swing.magnitude, length);

    /// <summary>How fast the body is really moving, which is what it leaves with when the hands let go.</summary>
    public Vector3 Velocity => lagVelocity + swingVelocity + Vector3.up * Climb;

    public Vector3 Swing => swing;
    public Vector3 SwingVelocity => swingVelocity;

    /// <summary>A pendulum rises as it swings out.</summary>
    private float Climb => length > 0.01f ? Vector3.Dot(swing, swingVelocity) / Mathf.Sqrt(Mathf.Max(length * length - swing.sqrMagnitude, 0.01f)) : 0f;

    public void CopyFrom(HangingBody other)
    {
        lag = other.lag;
        lagVelocity = other.lagVelocity;
        swing = other.swing;
        swingVelocity = other.swingVelocity;
        length = other.length;
    }

    public void Reset() => lag = lagVelocity = swing = swingVelocity = Vector3.zero;

    /// <summary>Catches a hold at speed. The arms take the shock and the swing gets the rest.</summary>
    public void Catch(Vector3 velocity)
    {
        Reset();
        lagVelocity = Vector3.up * velocity.y;
        swingVelocity = Flat(velocity);
    }

    /// <summary>Starts from a rope that isn't hanging straight down.</summary>
    /// <param name="hands">How far the hands are out from under the point that holds the rope.</param>
    public void HangOut(Vector3 hands, float rope, float scale)
    {
        length = rope + ArmLength * scale;
        swing = Vector3.ClampMagnitude(Flat(hands) * (length / Mathf.Max(rope, 0.01f)), length * MostSwing);
    }

    /// <summary>How far a point on the rope is from where it hangs at rest.</summary>
    /// <param name="along">Its distance from whatever holds the rope.</param>
    public Vector3 RopeShift(float along)
    {
        Vector3 away = swing * (along / Mathf.Max(length, 0.01f));
        return away + Vector3.up * Lift(away.magnitude, along);
    }

    public void Step(in Hang hang, float dt)
    {
        if (dt <= 0f)
            return;
        // A new hand on the rope changes how long it is, but the body stays where it is.
        length = Mathf.Max(hang.Rope + ArmLength * hang.Scale, 0.01f);
        int steps = Mathf.CeilToInt(dt / LongestStep);
        for (int i = 0; i < steps; i++)
            SmallStep(hang, hang.Pull / steps, dt / steps);
    }

    private void SmallStep(in Hang hang, Vector3 pull, float dt)
    {
        float weight = Mathf.Clamp01(hang.Weight);
        Vector3 before = lagVelocity;
        if (weight < 0.01f)
        {
            lag = Vector3.zero;
            lagVelocity = pull / dt;
        }
        else
        {
            bool two = hang.Hands > 1;
            float strength = hang.Standing ? Standing : (two ? TwoArms : OneArm) * (1f - LoadShare * Mathf.Clamp01(hang.Load));
            strength /= weight;
            float damping = two || hang.Standing ? TwoArmsDamping : OneArmDamping;
            Vector3 hangs = hang.Standing ? Vector3.zero : Vector3.down * (Gravity * hang.Scale / (strength * strength));

            // The hands have moved on and the body hasn't yet. Solved for the end of the step, so it can't ever blow up.
            lag -= pull;
            Vector3 steady = pull / dt * KeepUp;
            float drag = 2f * damping * strength;
            lagVelocity = (lagVelocity + ((hangs - lag) * (strength * strength) + steady * drag) * dt) / (1f + drag * dt + strength * strength * dt * dt);
            lag += lagVelocity * dt;
            float most = MostLag * hang.Scale;
            if (lag.magnitude > most)
                lag = lag.normalized * most;
        }

        Vector3 acceleration;
        if (hang.Swings && !hang.Standing)
        {
            float upright = Mathf.Sqrt(Mathf.Max(1f - swing.sqrMagnitude / (length * length), 0f));
            float drag = hang.Rope > 0f ? RopeDrag : ArmDrag;
            acceleration = -swing * (Gravity * hang.Scale / length * upright) - swingVelocity * drag + Flat(hang.Push);

            // What the arms do to the body, the body does back to whatever it's hanging from.
            Vector3 change = Flat(lagVelocity - before);
            bool stopping = Vector3.Dot(change, before) < 0f;
            swingVelocity -= change * ((stopping ? StopShare : StartShare) * weight);
        }
        else if (hang.Standing && hang.Rope > 0f)
        {
            // Standing there with a rope in hand holds it wherever it is.
            acceleration = -swingVelocity * 20f;
        }
        else
        {
            acceleration = -100f * swing - 20f * swingVelocity;
        }

        swingVelocity += acceleration * dt;
        swing += swingVelocity * dt;
        float limit = length * MostSwing;
        if (swing.magnitude > limit)
        {
            Vector3 outward = swing.normalized;
            swing = outward * limit;
            swingVelocity -= outward * Mathf.Max(Vector3.Dot(swingVelocity, outward), 0f);
        }
    }

    /// <summary>Bumps into something.</summary>
    /// <param name="push">How far the body had to be moved to get clear of it.</param>
    /// <returns>How hard, as a speed.</returns>
    public float Bump(Vector3 push)
    {
        float distance = push.magnitude;
        if (distance < 0.0001f)
            return 0f;
        Vector3 normal = push / distance;
        float speed = Mathf.Max(-Vector3.Dot(Velocity, normal), 0f);
        // Stays out of the rock instead of pressing on into it.
        swing += Flat(push);
        swingVelocity = Bounce(swingVelocity, normal);
        lagVelocity = Bounce(lagVelocity, normal);
        return speed;
    }

    private static Vector3 Bounce(Vector3 velocity, Vector3 normal)
    {
        float into = Vector3.Dot(velocity, normal);
        return into < 0f ? velocity - normal * (into * 1.2f) : velocity;
    }

    private static float Lift(float away, float length) =>
        length - Mathf.Sqrt(Mathf.Max(length * length - away * away, 0f));

    private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
}
