using PeakVR.XR;
using UnityEngine;

namespace PeakVR.Game;

/// <summary>Guesses where the player's chest, shoulders and back are, since only the head and hands are tracked.</summary>
public static class VRBody
{
    // Metres, from the base of the neck.
    private const float ShoulderDrop = 0.1f;
    private const float ShoulderWidth = 0.17f;
    /// <summary>Shoulder to wrist, as a share of eye height.</summary>
    private const float ArmShare = 0.35f;
    /// <summary>Necks don't turn much further than this without the shoulders coming along.</summary>
    private const float MaxNeckTurn = 60f;

    private static float heading;
    private static bool started;

    /// <summary>Which way the chest faces.</summary>
    public static Quaternion Rotation => VRRig.Rotation * Quaternion.Euler(0f, heading, 0f);

    public static float ArmLength => VRRig.StandingHeight * ArmShare * VRRig.Scale;

    /// <summary>The midpoint between the shoulders, which hand positions are shared relative to.</summary>
    public static Vector3 ShoulderCenter => VRRig.Neck + Vector3.down * (ShoulderDrop * VRRig.Scale);

    public static Vector3 Shoulder(int hand) =>
        ShoulderCenter + Rotation * Vector3.right * ((hand == 0 ? -ShoulderWidth : ShoulderWidth) * VRRig.Scale);

    private static Vector3 NeckInRoom => VRInput.HeadPosition + VRInput.HeadRotation * new Vector3(0f, -0.08f, -0.1f);

    public static void Tick()
    {
        if (!VRInput.HeadTracked)
            return;

        Vector3 forward = VRInput.HeadRotation * Vector3.forward;
        if (Mathf.Abs(forward.y) > 0.95f)
            forward = VRInput.HeadRotation * Vector3.up * -Mathf.Sign(forward.y);
        float head = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
        if (!started)
        {
            started = true;
            heading = head;
        }

        // With the hands out in front of the face, the chest is almost certainly facing that way too. Otherwise the player
        // may just be looking over their shoulder, for instance to find their backpack.
        Vector3 hands = ((VRInput.Left.Position + VRInput.Right.Position) * 0.5f - NeckInRoom).Flat();
        bool agree = VRInput.Left.Tracked && VRInput.Right.Tracked && hands.magnitude > 0.15f && Vector3.Angle(hands, forward.Flat()) < 40f;
        float turn = Mathf.DeltaAngle(heading, head);
        heading += turn * Utils.Smooth(agree ? 4f : 0.6f, Time.unscaledDeltaTime);
        turn = Mathf.DeltaAngle(heading, head);
        if (Mathf.Abs(turn) > MaxNeckTurn)
            heading += turn - Mathf.Sign(turn) * MaxNeckTurn;
        heading = Mathf.Repeat(heading, 360f);
    }

    /// <summary>
    /// True when a hand is over the shoulder or behind the back. Arms hanging at the sides mustn't count, so lower down
    /// the hand has to be further back and nearer the spine. Works from the last known spot, as headsets often lose
    /// sight of a hand back there.
    /// </summary>
    /// <param name="lenient">For putting a backpack on, where dropping it by accident is worse than wearing it by accident.</param>
    public static bool IsBehindBack(int hand, bool lenient = false)
    {
        Vector3 local = Quaternion.Euler(0f, -heading, 0f) * (VRInput.Get(hand).Position - NeckInRoom);
        if (local.y > 0.25f || local.y < -0.7f || local.z < -0.65f)
            return false;
        bool high = local.y > (lenient ? -0.45f : -0.3f);
        return high ? local.z < (lenient ? 0f : -0.05f) && Mathf.Abs(local.x) < 0.38f : local.z < -0.1f && Mathf.Abs(local.x) < 0.22f;
    }

    /// <summary>Hands can reach into rock, but things let go of in there would be lost. Returns the last clear spot on the way.</summary>
    public static Vector3 OutOfRock(Character character, Vector3 position, float radius)
    {
        Vector3 chest = character.TorsoPos();
        Vector3 reach = position - chest;
        float distance = reach.magnitude;
        if (distance < 0.01f || !Physics.SphereCast(chest, radius, reach / distance, out RaycastHit hit, distance, HelperFunctions.terrainMapMask, QueryTriggerInteraction.Ignore))
            return position;
        return chest + reach / distance * Mathf.Max(hit.distance - 0.05f, 0f);
    }
}
