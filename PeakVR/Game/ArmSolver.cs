using UnityEngine;

namespace PeakVR.Game;

/// <summary>
/// Works out where the elbow is between a shoulder and a hand. Headsets only track the hand, so this goes by where real
/// people's elbows are when their hand is in that place. How the hand is turned has no say in it: controllers tip and
/// twist all the time while the elbow stays where it is. The twist is spread along the arm instead.
/// </summary>
public sealed class ArmSolver
{
    private const float Smoothing = 25f;
    // Degrees a second. Only reaching behind the head gets anywhere near this.
    private const float MostSwingSpeed = 600f;
    private const float TwistSmoothing = 32f;
    private const float MostTwistSpeed = 900f;
    private const float UpperShare = 0.15f;
    private const float LowerShare = 0.6f;

    // Which way a right elbow points: a fixed direction, plus how much each axis of the hand's position changes it.
    // Fitted to 45 everyday arm poses, from hanging at the sides to climbing overhead. Right, up and forward of the chest.
    private static readonly Vector3 Always = new(0.74f, -0.63f, 0.17f);
    private static readonly Vector3 PerRight = new(-1.41f, -4.99f, -2.69f);
    private static readonly Vector3 PerUp = new(0f, 2.39f, 0.98f);
    private static readonly Vector3 PerForward = new(0.83f, -3.41f, -0.49f);

    private Vector3 bend;
    private Vector3 lastDirection;
    private float twist;
    private float shownTwist;
    private bool started;

    public Vector3 Elbow { get; private set; }
    /// <summary>Forward along each bone, up towards the elbow's point.</summary>
    public Quaternion Upper { get; private set; } = Quaternion.identity;
    public Quaternion Lower { get; private set; } = Quaternion.identity;
    /// <summary>Which way the palm would face if the hand were in line with the forearm. Never flips over.</summary>
    public Vector3 Palm { get; private set; }

    public void Restart() => started = false;

    /// <param name="hand">Forward along the fingers, up out of the palm.</param>
    /// <param name="body">Which way the chest faces.</param>
    /// <param name="palmAtRest">Where the palm faces when nothing is twisted, with the forearm forward and the elbow pointing up.</param>
    public void Solve(Vector3 shoulder, Vector3 wrist, Quaternion hand, float upper, float lower, Quaternion body, bool left, Vector3 palmAtRest, float dt)
    {
        Vector3 fingers = hand * Vector3.forward, palm = hand * Vector3.up;
        Vector3 reach = wrist - shoulder;
        float distance = reach.magnitude;
        Vector3 direction = distance > 0.001f ? reach / distance : body * Vector3.forward;

        // A little longer rather than letting the hand come off, for players whose arms are longer than was guessed.
        float stretch = Mathf.Max(distance / ((upper + lower) * 0.999f), 1f);
        upper *= stretch;
        lower *= stretch;
        distance = Mathf.Max(distance, Mathf.Abs(upper - lower) + 0.001f);
        float along = (upper * upper + distance * distance - lower * lower) / (2f * distance);
        float outward = Mathf.Sqrt(Mathf.Max(upper * upper - along * along, 0f));

        Vector3 target = Bend(reach / (upper + lower), direction, body, left);
        if (started)
        {
            // Carried along with the arm first, so smoothing only ever slows down the swing and never the arm itself.
            Vector3 carried = Vector3.ProjectOnPlane(Carry(lastDirection, direction, bend), direction).normalized;
            float swing = Vector3.SignedAngle(carried, target, direction);
            float step = Mathf.Min(Mathf.Abs(swing) * (1f - Mathf.Exp(-Smoothing * dt)), MostSwingSpeed * dt);
            bend = Quaternion.AngleAxis(Mathf.Sign(swing) * step, direction) * carried;
        }
        else
        {
            bend = target;
        }
        lastDirection = direction;

        Elbow = shoulder + direction * along + bend * outward;
        Vector3 upperArm = (Elbow - shoulder).normalized, lowerArm = (wrist - Elbow).normalized;
        Vector3 upperBend = Carry(direction, upperArm, bend), lowerBend = Carry(direction, lowerArm, bend);

        // A hand folded right back could have got there by twisting either way, so keep whatever it was.
        bool clear = !started || Vector3.Angle(lowerArm, fingers) < 150f;
        if (clear)
        {
            float now = Vector3.SignedAngle(Quaternion.LookRotation(lowerArm, lowerBend) * palmAtRest, Carry(fingers, lowerArm, palm), lowerArm);
            twist = started ? twist + Mathf.DeltaAngle(twist, now) : now;
            if (Mathf.Abs(twist) > 200f)
                twist -= 360f * Mathf.Sign(twist);
        }
        float follow = started ? 1f - Mathf.Exp(-TwistSmoothing * dt) : 1f;
        shownTwist = started ? Mathf.MoveTowards(shownTwist, Mathf.Lerp(shownTwist, twist, follow), MostTwistSpeed * dt) : twist;
        Vector3 facing = Vector3.ProjectOnPlane(clear ? Carry(fingers, lowerArm, palm) : Palm, lowerArm).normalized;
        Palm = started ? Vector3.Slerp(Palm, facing, follow).normalized : facing;
        started = true;

        Upper = Quaternion.AngleAxis(shownTwist * UpperShare, upperArm) * Quaternion.LookRotation(upperArm, upperBend);
        Lower = Quaternion.AngleAxis(shownTwist * LowerShare, lowerArm) * Quaternion.LookRotation(lowerArm, lowerBend);
    }

    /// <param name="hand">From the shoulder, in arm lengths.</param>
    private static Vector3 Bend(Vector3 hand, Vector3 direction, Quaternion body, bool left)
    {
        Vector3 local = Quaternion.Inverse(body) * hand;
        if (left)
            local.x = -local.x;
        Vector3 pole = Always + PerRight * local.x + PerUp * local.y + PerForward * local.z;
        if (left)
            pole.x = -pole.x;
        Vector3 bend = Vector3.ProjectOnPlane(body * pole, direction);
        // Right behind the shoulder there's no telling, so it points down there.
        return bend.sqrMagnitude > 0.0001f ? bend.normalized : Vector3.ProjectOnPlane(body * new Vector3(0f, -1f, -0.1f), direction).normalized;
    }

    /// <summary>Turns a direction along with whatever it's attached to, by the shortest way round.</summary>
    private static Vector3 Carry(Vector3 from, Vector3 to, Vector3 what) => Quaternion.FromToRotation(from, to) * what;
}
