using UnityEngine;

namespace PeakVR.Game;

/// <summary>What a hand can bump into.</summary>
public interface IHandWorld
{
    /// <summary>Moves a ball in a straight line and says where it hits something first.</summary>
    bool Sweep(Vector3 from, Vector3 direction, float distance, float radius, out float travelled, out Vector3 normal);

    /// <summary>The way out for a ball that's inside something already.</summary>
    bool PushOut(Vector3 at, float radius, out Vector3 push);

    /// <summary>True when the player could see this spot and there's nothing there.</summary>
    bool IsOpen(Vector3 at, float radius);
}

/// <summary>
/// Stops the hand the player sees at solid things, while the real one carries on through. It slides along the surface to
/// stay as close to the real hand as it can.
/// </summary>
public sealed class SolidHand
{
    private const int MostSlides = 4;
    /// <summary>As a share of the hand's size: how far to stay off surfaces, so the next move doesn't start inside one.</summary>
    private const float Skin = 0.08f;
    private const float CatchUpRate = 40f;
    /// <summary>Hands that are further apart than this many hand sizes were moved by the game, not by the player.</summary>
    private const float Leap = 25f;

    private bool started;

    /// <summary>Where the hand is drawn.</summary>
    public Vector3 Position { get; private set; }

    /// <summary>From the real hand to the one that's drawn, so out of whatever is in the way.</summary>
    public Vector3 Pushed { get; private set; }

    public bool Touching { get; private set; }
    public Vector3 Normal { get; private set; }

    /// <summary>Puts the hand somewhere, such as on the hold it was gripping.</summary>
    public void Put(Vector3 position)
    {
        started = true;
        Position = position;
        Pushed = Vector3.zero;
        Touching = false;
    }

    public void Restart()
    {
        started = false;
        Touching = false;
        Pushed = Vector3.zero;
    }

    /// <param name="real">Where the controller is.</param>
    /// <param name="clear">Somewhere near the player that's never inside anything, for when the hand has to start over.</param>
    public Vector3 Move(Vector3 real, Vector3 clear, float radius, IHandWorld world, float dt)
    {
        if (!started || (real - Position).magnitude > Leap * radius)
        {
            started = true;
            Position = clear;
            Pushed = Vector3.zero;
        }

        Vector3 position = Position;
        Vector3 normal = Vector3.zero;
        bool hit = false;
        // Something moved into the hand, or it has only just appeared.
        if (world.PushOut(position, radius, out Vector3 push))
        {
            position += push;
            normal = push.normalized;
            hit = true;
        }

        float skin = radius * Skin;
        // Coming free of something, the hand glides back to the real one instead of snapping to it.
        Vector3 behind = Pushed.magnitude > skin ? Pushed * Mathf.Exp(-CatchUpRate * dt) : Vector3.zero;
        Vector3 left = real + behind - position;
        for (int i = 0; i < MostSlides; i++)
        {
            float distance = left.magnitude;
            if (distance < 0.0001f)
                break;
            Vector3 direction = left / distance;
            if (!world.Sweep(position, direction, distance + skin, radius, out float travelled, out Vector3 surface))
            {
                position += left;
                break;
            }

            float moved = Mathf.Clamp(travelled - skin, 0f, distance);
            position += direction * moved;
            left -= direction * moved;
            Vector3 along = left - surface * Mathf.Min(Vector3.Dot(left, surface), 0f);
            // In a corner, the only way left is along the crease. Without this it would rattle between both sides.
            if (hit && Vector3.Dot(along, normal) < -0.0001f)
            {
                Vector3 crease = Vector3.Cross(normal, surface);
                along = crease.sqrMagnitude > 0.0001f ? crease * (Vector3.Dot(left, crease) / crease.sqrMagnitude) : Vector3.zero;
            }
            left = along;
            normal = surface;
            hit = true;
        }

        // Caught behind an edge that the real hand has already gone round.
        if (hit && (real - position).magnitude > radius && world.IsOpen(real, radius))
            position = Vector3.Lerp(position, real, 1f - Mathf.Exp(-CatchUpRate * dt));

        Position = position;
        Pushed = position - real;
        Touching = hit && Pushed.magnitude > skin * 2f;
        if (hit)
            Normal = normal;
        return position;
    }
}
