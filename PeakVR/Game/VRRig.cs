using System.Collections.Generic;
using System.Linq;
using PeakVR.UI;
using PeakVR.XR;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace PeakVR.Game;

/// <summary>
/// Places the player's real room in PEAK's world. While walking, the room follows the scout's body; while climbing,
/// <see cref="VRClimber"/> moves the room so the hands stay on the rock.
/// </summary>
public static class VRRig
{
    private const string RigName = "PeakVR Rig";
    public const float DefaultEyeHeight = 1.6f;
    private const float MinStandingEyeHeight = 1.1f;
    /// <summary>How far the head may lean away from the body before the wall it's leaning through pushes back, in metres.</summary>
    private const float MaxLean = 0.45f;
    private const float HeadRadius = 0.13f;
    // How far the player can lean before the scout takes a step after them, standing up, bent over and sitting down.
    private const float StandingSlack = 0.12f;
    private const float BentSlack = 0.25f;
    private const float SeatedSlack = 0.3f;
    /// <summary>How far ahead to look for walls and drops.</summary>
    private const float LookAhead = 0.08f;
    /// <summary>Faster than anyone walks around a room, so it must be the headset finding its place again.</summary>
    private const float MostHeadSpeed = 3f;
    /// <summary>How far the player can lean out over a drop before the scout steps off it.</summary>
    private const float LeanOverEdge = 0.4f;
    private const float EdgeDrop = 0.7f;

    private static Camera camera;
    private static Vector3 origin;
    private static float yaw;

    // Real-world eye height when standing (or sitting) normally.
    private static float neutralEyeHeight = DefaultEyeHeight;
    private static bool neutralMeasured;
    private static float neutralCandidateTime;
    private static float lowerCandidateTime;

    // PEAK's own eye height, measured from the scout once it stands still.
    private static float scoutEyeHeight;
    private static float scoutSampleTime;

    private static Character trackedCharacter;
    private static Vector3 smoothBody;
    private static float bodyAboveGround;
    private static float groundY;
    private static float heightOffset;
    private static bool wasGrounded;
    private static float buttonCrouch;
    private static bool wasOwnView;
    private static bool wasClimbing;

    private static UniversalAdditionalCameraData cameraData;

    // Body moves made to follow the player's own steps. The view must not follow those, or walking would count twice.
    private static readonly StepWalker Walker = new();
    private static Vector3 stepsNow;
    private static Vector3 stepsBefore;
    /// <summary>Where the body was before the last physics step, leaving out the player's own steps.</summary>
    private static Vector3 bodyBefore;
    /// <summary>Where the body was when the physics step that's going on started.</summary>
    private static Vector3 stepFrom;
    private static bool stepPending;
    private static Vector3 lastNeck;
    private static Vector3 headVelocity;

    private static readonly List<Rigidbody> Parts = new();
    private static Character partsOwner;

    private static Vector3 neutralHead;
    private static float neutralHeading;
    private static bool poseAnchored;

    /// <summary>Tracking space. Children positioned in metres end up in the right place and size.</summary>
    public static Transform Root { get; private set; }

    public static Camera Camera => camera;

    /// <summary>PEAK units per real metre.</summary>
    public static float Scale { get; private set; } = 1f;

    /// <summary>True when the player is looking out of their own scout's eyes.</summary>
    public static bool InBody { get; private set; }

    public static bool Spectating { get; private set; }

    private static int posedFrame = -1;

    /// <summary>True once something has decided where the player is looking from this frame.</summary>
    public static bool PosedThisFrame => posedFrame == Time.frameCount;

    /// <summary>Where the current camera was before PeakVR took it over.</summary>
    public static Vector3 StartPosition { get; private set; }
    public static float StartHeading { get; private set; }

    /// <summary>Which way the legs should be walking because of the player's real steps, as if it were a stick.</summary>
    public static Vector2 Legs { get; private set; }

    /// <summary>How fast the game, rather than the player, is moving the view. Drives the comfort vignette.</summary>
    public static float ArtificialSpeed { get; private set; }

    /// <summary>How the game is moving the player through the world, which anything they let go of keeps doing.</summary>
    public static Vector3 Velocity { get; private set; }

    public static Quaternion Rotation => Quaternion.Euler(0f, yaw, 0f);
    public static float Yaw => yaw;
    public static Vector3 Head => ToWorld(VRInput.HeadPosition);
    public static Quaternion HeadRotation => Rotation * VRInput.HeadRotation;
    /// <summary>Where the head sits on the neck, which stays put when the player only looks around.</summary>
    public static Vector3 Neck => ToWorld(NeckInRoom);
    private static Vector3 NeckInRoom => VRInput.HeadPosition + VRInput.HeadRotation * new Vector3(0f, -0.08f, -0.1f);
    /// <summary>How far the scout's chest is below its eyes, in units.</summary>
    public static float TorsoDrop { get; private set; } = 0.6f;
    public static float EyeHeight => neutralEyeHeight;
    /// <summary>How high the eyes are in the game when standing, which for a seated player is higher than they really are.</summary>
    public static float StandingHeight => VRSettings.Seated ? DefaultEyeHeight : neutralEyeHeight;
    public static float HeadHeight => VRInput.HeadPosition.y;

    public static Vector3 Origin
    {
        get => origin;
        set => origin = value;
    }

    private static float SeatedLift => VRSettings.Seated ? DefaultEyeHeight - neutralEyeHeight : 0f;
    private static float VerticalOffset => SeatedLift + VRSettings.HeightAdjust.Value;

    public static Vector3 ToWorld(Vector3 tracking) =>
        origin + Rotation * ((tracking + Vector3.up * VerticalOffset) * Scale);

    public static Quaternion ToWorld(Quaternion tracking) => Rotation * tracking;

    public static Vector3 DirectionToWorld(Vector3 tracking) => Rotation * tracking;

    public static Vector3 HandPosition(int hand) => ToWorld(VRInput.Get(hand).Position);

    public static Pose Aim(VRController controller) => new(ToWorld(controller.AimPosition), ToWorld(controller.AimRotation));

    public static void Initialize()
    {
        VRSession.Recentered += () =>
        {
            neutralMeasured = false;
            neutralCandidateTime = 0f;
            poseAnchored = false;
        };
    }

    /// <summary>Hooks the rig up to whichever camera the game is using.</summary>
    public static void Attach(Camera target)
    {
        if (target == camera && Root != null)
            return;

        camera = target;
        poseAnchored = false;
        if (target == null)
            return;

        Transform cameraTransform = target.transform;
        if (cameraTransform.parent && cameraTransform.parent.name == RigName)
        {
            // Back from a cutscene to a camera that already has its rig.
            Root = cameraTransform.parent;
        }
        else
        {
            StartPosition = cameraTransform.position;
            StartHeading = cameraTransform.eulerAngles.y;
            origin = StartPosition;
            yaw = StartHeading;
            Root = new GameObject(RigName).transform;
            // Live and die with the camera, so its scene unloading cleans up both.
            if (target.gameObject.scene.name == "DontDestroyOnLoad")
                Object.DontDestroyOnLoad(Root.gameObject);
            else
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(Root.gameObject, target.gameObject.scene);
            // Unity scales the distance between the eyes by the camera's parent, which is what sells the world's size.
            cameraTransform.SetParent(Root, worldPositionStays: false);
            cameraTransform.localScale = Vector3.one;
        }
        target.nearClipPlane = Mathf.Min(target.nearClipPlane, 0.05f);
        cameraData = target.GetUniversalAdditionalCameraData();
        cameraData.allowXRRendering = true;
        VRCanvases.AttachTo(target);
        Apply();
    }

    public static void Turn(float degrees)
    {
        if (degrees == 0f)
            return;
        Vector3 pivot = Head;
        yaw = Mathf.Repeat(yaw + degrees, 360f);
        origin += pivot - Head;
        VRClimber.Turned();
    }

    /// <summary>Writes the rig and the newest headset pose to the scene.</summary>
    public static void Apply()
    {
        if (Root == null)
            return;

        // Unity can't do this with the menus drawn on top, and writes a warning to the log every single frame about it.
        if (cameraData && cameraData.antialiasing == AntialiasingMode.TemporalAntiAliasing)
            cameraData.antialiasing = AntialiasingMode.None;
        Root.SetPositionAndRotation(origin, Rotation);
        Root.localScale = Vector3.one * Scale;
        if (camera != null)
            PlaceHead(camera.transform);
    }

    private static void PlaceHead(Transform cameraTransform)
    {
        if (cameraTransform.parent != Root)
            return;
        cameraTransform.localPosition = VRInput.HeadPosition + Vector3.up * VerticalOffset;
        cameraTransform.localRotation = VRInput.HeadRotation;
    }

    /// <summary>Learns how tall the player is, so a short or tall player still sees PEAK at scout height.</summary>
    public static void MeasurePlayer()
    {
        if (!VRInput.HeadTracked)
            return;

        float height = VRInput.HeadPosition.y;
        float dt = Time.unscaledDeltaTime;

        if (!neutralMeasured)
        {
            bool plausible = VRSettings.Seated ? height > -1f : height > MinStandingEyeHeight;
            neutralCandidateTime = plausible ? neutralCandidateTime + dt : 0f;
            if (neutralCandidateTime > 0.75f)
            {
                neutralEyeHeight = height;
                neutralMeasured = true;
                Plugin.Log.LogInfo($"Eye height measured at {height:0.00} m ({VRSettings.Position.Value}).");
            }
            return;
        }

        if (VRSettings.Seated)
        {
            // Picking Seated and then sitting down leaves the first reading far too high. Leaning never moves this much.
            neutralCandidateTime = Mathf.Abs(height - neutralEyeHeight) > 0.2f ? neutralCandidateTime + dt : 0f;
            if (neutralCandidateTime > 1.5f)
            {
                neutralEyeHeight = height;
                neutralCandidateTime = 0f;
            }
            return;
        }

        // Standing taller for a moment means the first reading was low; standing lower for a long time means it was high.
        // Neither may happen because of a crouch or a jump, so both need to hold.
        neutralCandidateTime = height > neutralEyeHeight + 0.03f ? neutralCandidateTime + dt : 0f;
        lowerCandidateTime = height < neutralEyeHeight - 0.03f && height > neutralEyeHeight - 0.15f ? lowerCandidateTime + dt : 0f;
        if (neutralCandidateTime > 1f || lowerCandidateTime > 8f)
        {
            neutralEyeHeight = height;
            neutralCandidateTime = lowerCandidateTime = 0f;
        }
    }

    public static void OnPositionSettingChanged()
    {
        neutralMeasured = false;
        neutralCandidateTime = lowerCandidateTime = 0f;
        neutralEyeHeight = DefaultEyeHeight;
    }

    /// <summary>How high PEAK's camera would be if the scout looked straight ahead. Its head really turns with the player's.</summary>
    private static float ScoutEyes(Character character)
    {
        Transform head = character.GetBodypart(BodypartType.Head).transform;
        return head.position.y + head.TransformVector(Vector3.up).magnitude;
    }

    private static void UpdateScale(Character character)
    {
        CharacterData data = character.data;
        bool still = data.isGrounded && !data.isCrouching && !data.isSprinting && data.currentRagdollControll > 0.95f
                     && data.avarageVelocity.sqrMagnitude < 0.1f && character.input.movementInput == Vector2.zero;
        if (still)
        {
            float sample = ScoutEyes(character) - data.groundPos.y;
            if (sample > 0.3f && scoutSampleTime < 1f)
            {
                scoutSampleTime += Time.deltaTime;
                scoutEyeHeight = scoutEyeHeight <= 0f ? sample : Mathf.Lerp(scoutEyeHeight, sample, Utils.Smooth(4f, Time.deltaTime));
                TorsoDrop = Mathf.Max(ScoutEyes(character) - character.TorsoPos().y, 0.1f);
                if (scoutSampleTime >= 1f)
                    Plugin.Log.LogInfo($"Scout eye height is {scoutEyeHeight:0.00} units.");
            }
        }

        if (scoutEyeHeight <= 0f)
            scoutEyeHeight = Mathf.Max(ScoutEyes(character) - (character.HipPos().y - data.targetHipHeight), 0.5f);

        float target = scoutEyeHeight / StandingHeight * VRSettings.WorldScale.Value;
        if (Mathf.Abs(target - Scale) < 0.0005f)
            return;

        // Resize around the feet so the floor stays where it is.
        Vector3 feet = Head.WithY(origin.y);
        Scale = Mathf.Abs(target - Scale) > 0.2f ? target : Mathf.Lerp(Scale, target, Utils.Smooth(3f, Time.deltaTime));
        Vector3 moved = Head.WithY(origin.y);
        origin += feet - moved;
    }

    /// <summary>Replaces PEAK's first-person camera.</summary>
    public static void FollowBody(Character character)
    {
        float dt = Time.deltaTime;
        posedFrame = Time.frameCount;
        Spectating = false;
        InBody = true;

        if (character != trackedCharacter)
        {
            trackedCharacter = character;
            scoutSampleTime = 0f;
            SnapToBody(character);
        }

        UpdateScale(character);
        if (!wasOwnView)
            SnapToBody(character);
        wasOwnView = true;

        Vector3 before = origin;
        Vector3 body = Body(character);

        if (VRClimber.ControlsView)
        {
            origin = VRClimber.SolveOrigin(character, dt);
            smoothBody = body;
            heightOffset = 0f;
            wasGrounded = false;
            groundY = origin.y;
            wasClimbing = true;
            ArtificialSpeed = VRClimber.ArtificialSpeed;
            MeasureVelocity(before, dt);
            Apply();
            return;
        }

        if ((body - smoothBody).sqrMagnitude > 9f * Scale * Scale)
        {
            // Warped somewhere else: a campfire, a respawn, a cannon.
            SnapToBody(character);
            Velocity = Vector3.zero;
            Apply();
            return;
        }

        Vector3 lastSmooth = smoothBody;
        smoothBody = Vector3.Lerp(smoothBody, body, Utils.Smooth(14f, dt));
        origin += (smoothBody - lastSmooth).Flat();
        origin.y = FloorHeight(character, body, dt);
        KeepHeadOutOfWalls(character);

        if (dt > 0f)
            ArtificialSpeed = Mathf.Lerp(ArtificialSpeed, (origin - before).magnitude / dt / Scale, Utils.Smooth(10f, dt));
        MeasureVelocity(before, dt);
        Apply();
    }

    private static void MeasureVelocity(Vector3 before, float dt)
    {
        if (dt > 0f)
            Velocity = Vector3.Lerp(Velocity, (origin - before) / dt, Utils.Smooth(15f, dt));
    }

    private static float FloorHeight(Character character, Vector3 body, float dt)
    {
        CharacterData data = character.data;
        bool grounded = data.isGrounded && data.currentRagdollControll > 0.7f;
        float previous = origin.y;
        float target;

        if (grounded)
        {
            groundY = wasGrounded ? Mathf.Lerp(groundY, data.groundPos.y, Utils.Smooth(10f, dt)) : data.groundPos.y;
            if (!data.isCrouching)
                bodyAboveGround = Mathf.Lerp(bodyAboveGround, body.y - data.groundPos.y, Utils.Smooth(2f, dt));

            // Crouching for real already lowers the headset; only a button crouch needs the view lowered.
            bool virtualCrouch = data.isCrouching && !VRLocomotion.CrouchedForReal;
            buttonCrouch = Mathf.MoveTowards(buttonCrouch, virtualCrouch ? 1f : 0f, dt * 5f);
            target = groundY - Utils.SmoothStep01(buttonCrouch) * scoutEyeHeight * 0.4f;
        }
        else
        {
            // Falling, jumping, or knocked over: ride along with the body, which also sinks the view when it collapses.
            buttonCrouch = Mathf.MoveTowards(buttonCrouch, 0f, dt * 5f);
            target = body.y - bodyAboveGround;
        }

        // Whenever the way the floor is measured changes, keep the view where it is and ease into the new height.
        if (grounded != wasGrounded || wasClimbing)
            heightOffset = previous - target;
        wasGrounded = grounded;
        wasClimbing = false;
        heightOffset = Mathf.Clamp(heightOffset, -2f * Scale, 2f * Scale) * (1f - Utils.Smooth(9f, dt));
        return target + heightOffset;
    }

    /// <summary>Stops the player from seeing through rock by stepping or leaning into it.</summary>
    private static void KeepHeadOutOfWalls(Character character)
    {
        Vector3 chest = (smoothBody + InterpolatedSteps()).WithY(character.TorsoPos().y);
        Vector3 lean = (Neck - chest).Flat();
        float maxLean = MaxLean * Scale;
        if (lean.magnitude > maxLean)
            origin -= lean - lean.normalized * maxLean;

        Vector3 head = Head;
        Vector3 toHead = head - chest;
        if (Physics.Raycast(chest, toHead.normalized, out RaycastHit hit, toHead.magnitude + HeadRadius * Scale, HelperFunctions.terrainMapMask))
        {
            float depth = toHead.magnitude + HeadRadius * Scale - hit.distance;
            origin += Vector3.Project(-toHead.normalized * depth, hit.normal).Flat();
        }
    }

    /// <summary>
    /// Walks the scout to where the player is standing in their room, by adding to the stick. Everything that can stop a
    /// scout from walking still does. Runs whenever PEAK reads its controls, even while a menu is open.
    /// </summary>
    public static void WalkAfterPlayer(Character character, CharacterInput input)
    {
        float dt = Time.deltaTime;
        if (dt <= 0f)
            return;
        Vector3 neck = NeckInRoom;
        Vector3 velocity = Vector3.ClampMagnitude(((neck - lastNeck) / dt).Flat(), MostHeadSpeed);
        lastNeck = neck;
        headVelocity = Vector3.Lerp(headVelocity, velocity, Utils.Smooth(12f, dt));

        Vector2 push = Vector2.zero;
        if (CanWalk(character))
        {
            Vector3 offset = (Neck - (smoothBody + stepsNow)).Flat();
            float bent = Mathf.InverseLerp(0.95f, 0.7f, HeadHeight / neutralEyeHeight);
            float slack = VRSettings.Seated ? SeatedSlack : Mathf.Lerp(StandingSlack, BentSlack, bent);
            Vector3 world = Walker.Follow(offset, DirectionToWorld(headVelocity) * Scale, slack, Pace(character), Scale);
            push = ToStick(character, AvoidObstacles(character, world, offset.magnitude));
        }
        else
        {
            Walker.Stop();
        }

        if (Walker.Walking)
            input.movementInput = Vector2.ClampMagnitude(input.movementInput + push, 1f);
        // Real steps are slow next to a scout's, so the legs would hardly lift if they went by speed alone.
        Vector2 legs = Walker.Walking && push != Vector2.zero ? push.normalized * Mathf.Clamp(0.35f + push.magnitude * 1.3f, 0f, 1f) : Vector2.zero;
        Legs = Vector2.Lerp(Legs, legs, Utils.Smooth(10f, dt));
    }

    private static bool CanWalk(Character character)
    {
        CharacterData data = character.data;
        return InBody && !VRClimber.ControlsView && character == trackedCharacter && VRInput.HeadTracked && data.currentRagdollControll > 0.9f
               && !data.carrier && !data.isClimbingAnything && !data.currentClimbHandle;
    }

    /// <summary>How fast a fully pushed stick would move the scout, going by the way PEAK pushes and slows it down.</summary>
    private static float Pace(Character character)
    {
        CharacterMovement movement = character.refs.movement;
        return movement.GetMovementForce() * character.data.currentRagdollControll / 60f / Mathf.Max(1f - movement.drag, 0.01f);
    }

    /// <summary>PEAK reads the stick relative to where the player is looking.</summary>
    private static Vector2 ToStick(Character character, Vector3 world)
    {
        Vector3 forward = character.data.lookDirection.Flat().normalized;
        return new Vector2(Vector3.Dot(world, Vector3.Cross(Vector3.up, forward)), Vector3.Dot(world, forward));
    }

    private static Vector3 AvoidObstacles(Character character, Vector3 push, float distance)
    {
        float strength = push.magnitude;
        if (strength < 0.001f)
            return Vector3.zero;
        Vector3 step = push / strength * (LookAhead * Scale);
        if (FindRoom(character, ref step) && !(character.data.isGrounded && distance < LeanOverEdge * Scale && IsEdge(character, step)))
            return Walker.Redirect(step / (LookAhead * Scale) * strength);
        Walker.Stop();
        return Vector3.zero;
    }

    /// <summary>Notes where the body is before PEAK's physics moves it. Runs after everything has had its say.</summary>
    public static void BeforePhysics(Character character)
    {
        CountSteps(character);
        stepFrom = CenterOfMass(character);
        stepPending = true;
        bodyBefore = stepFrom - stepsNow;
        stepsBefore = stepsNow;
        Walker.Advance(character.data.worldMovementInput_Lerp.Flat());
    }

    /// <summary>Works out how much of the last physics step was the player's own walking. Does nothing if that's done already.</summary>
    public static void CountSteps(Character character)
    {
        if (!stepPending)
            return;
        stepPending = false;
        stepsNow += Walker.Credit((CenterOfMass(character) - stepFrom).Flat(), Pace(character), Time.fixedDeltaTime);
    }

    /// <summary>Slides a step along a wall that's in the way. Returns false if there's no way past.</summary>
    private static bool FindRoom(Character character, ref Vector3 step)
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            float length = step.magnitude;
            if (length < 0.001f * Scale)
                return false;
            if (!Physics.SphereCast(character.TorsoPos(), 0.2f * Scale, step / length, out RaycastHit hit, length + 0.1f * Scale, HelperFunctions.terrainMapMask, QueryTriggerInteraction.Ignore))
                return true;
            step = Vector3.ProjectOnPlane(step, hit.normal.Flat().normalized).Flat();
        }
        return false;
    }

    /// <summary>
    /// True when the next step has nothing under it. Leaning out to look down a cliff shouldn't tip the scout over it,
    /// so the feet stay put until the player really walks off.
    /// </summary>
    private static bool IsEdge(Character character, Vector3 step)
    {
        Vector3 ahead = character.TorsoPos() + step + step.normalized * (0.2f * Scale);
        float down = character.TorsoPos().y - character.data.groundPos.y + EdgeDrop * Scale;
        return !Physics.SphereCast(ahead, 0.1f * Scale, Vector3.down, out _, down, HelperFunctions.terrainMapMask, QueryTriggerInteraction.Ignore);
    }

    private static void FindParts(Character character)
    {
        if (character == partsOwner && Parts.Count > 0 && Parts.TrueForAll(p => p))
            return;
        partsOwner = character;
        Parts.Clear();
        Parts.AddRange(character.refs.ragdoll.partList.Select(p => p.Rig).Where(r => r));
    }

    /// <summary>How far time has got between the last physics step and the next.</summary>
    private static float StepBlend => Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime);

    /// <summary>Where PEAK has moved the body to, leaving out the player's own steps.</summary>
    private static Vector3 Body(Character character) =>
        Vector3.Lerp(bodyBefore, CenterOfMass(character) - stepsNow, StepBlend);

    private static Vector3 InterpolatedSteps() => Vector3.Lerp(stepsBefore, stepsNow, StepBlend);

    private static void SnapToBody(Character character)
    {
        stepsNow = stepsBefore = Vector3.zero;
        stepPending = false;
        Walker.Restart();
        Vector3 body = CenterOfMass(character);
        bodyBefore = body;
        smoothBody = body;
        CharacterData data = character.data;
        if (bodyAboveGround <= 0f)
            bodyAboveGround = Mathf.Max(data.targetHipHeight, 0.3f);
        if (!wasOwnView)
            yaw = data.lookValues.x - VRInput.HeadRotation.eulerAngles.y;
        groundY = data.isGrounded ? data.groundPos.y : body.y - bodyAboveGround;
        origin = Vector3.zero;
        origin = (body - Neck).Flat().WithY(groundY);
        heightOffset = 0f;
        wasGrounded = data.isGrounded;
    }

    /// <summary>Steadier than any single bone: the walk animation swings limbs in opposite directions.</summary>
    private static Vector3 CenterOfMass(Character character)
    {
        FindParts(character);
        Vector3 sum = Vector3.zero;
        float mass = 0f;
        foreach (Rigidbody part in Parts)
        {
            sum += part.position * part.mass;
            mass += part.mass;
        }
        return mass > 0f ? sum / mass : character.TorsoPos();
    }

    /// <summary>
    /// Shows a view the game chose, such as a cutscene, the title screen or spectating. The player can still look and
    /// lean around it; only its position and heading are used, because tilting someone's horizon makes them sick.
    /// </summary>
    public static void FollowPose(Vector3 position, float heading, bool spectating, bool followHeading = true)
    {
        posedFrame = Time.frameCount;
        Spectating = spectating;
        InBody = false;
        wasOwnView = false;
        ArtificialSpeed = 0f;

        if (!poseAnchored && VRInput.HeadTracked)
        {
            neutralHead = VRInput.HeadPosition;
            neutralHeading = VRInput.HeadRotation.eulerAngles.y;
            yaw = heading - neutralHeading;
            poseAnchored = true;
        }
        else if (followHeading)
        {
            yaw = heading - neutralHeading;
        }

        origin = position - Rotation * ((neutralHead + Vector3.up * VerticalOffset) * Scale);
        Apply();
    }

    /// <summary>Makes the next <see cref="FollowPose"/> treat the player's current pose as straight ahead.</summary>
    public static void ResetPoseAnchor() => poseAnchored = false;
}
