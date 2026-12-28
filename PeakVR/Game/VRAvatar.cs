using System;
using System.Collections.Generic;
using System.Linq;
using PeakVR.UI;
using PeakVR.XR;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace PeakVR.Game;

/// <summary>
/// The rest of the player's own scout. Looking down shows a copy of the body, lined up under the headset and without its
/// head or arms, because <see cref="VRHands"/> draws those arms. Mirrors and every other camera show the scout itself,
/// the way friends see it.
/// </summary>
public static class VRAvatar
{
    private const float RefreshInterval = 1f;
    /// <summary>
    /// Scouts have big heads and low shoulders. This is how far the shoulders come up from there towards the player's own,
    /// as a compromise between looking like a scout and having arms that start in the right place.
    /// </summary>
    private const float ShoulderRaise = 0.55f;
    /// <summary>
    /// A scout's chest sticks out 25 cm in front of its spine, but the player's eyes only come 10 cm forward when they look
    /// down, so all they'd see is chest. The whole body moves back out of the way, and the feet by this share of it.
    /// </summary>
    private const float FeetShare = 0.35f;

    private struct Joint
    {
        public Transform Source, Copy;
        public Vector3 Position;
        public Quaternion Rotation;
    }

    private static readonly List<Renderer> Own = new();
    private static readonly HashSet<Renderer> Known = new();
    private static readonly List<(Renderer Source, Renderer Copy)> Pieces = new();
    private static readonly List<Joint> Joints = new();
    private static readonly Dictionary<Transform, Transform> Copies = new();
    private static readonly Transform[] HiddenArms = new Transform[2];
    private static readonly Vector3[] Shoulders = new Vector3[2];

    private static Character owner;
    private static ScoutRig rig;
    private static GameObject root;
    private static Transform head;
    private static Transform hiddenHead;
    private static Vector3 headPosition;
    private static float nextRefresh;
    private static bool shown;
    private static bool fromInside = true;
    private static bool listening;
    private static float turnWeight;

    // How the scout's pose is bent to fit the player, worked out once per placement.
    private static Vector3 middle, shift, behind;
    private static Quaternion turn = Quaternion.identity;
    private static float floor, height, stretch = 1f;

    /// <summary>Everything that bends with the scout: skin, clothes and costumes.</summary>
    public static IEnumerable<SkinnedMeshRenderer> Skins => Own.OfType<SkinnedMeshRenderer>().Where(IsUsable);

    /// <summary>Goes up when the scout puts something new on, which the arms have to wear too.</summary>
    public static int Version { get; private set; }

    /// <summary>True while the headset itself is being drawn, and false for mirrors and the like.</summary>
    public static bool FromInside => fromInside;

    public static void Update(Character character, bool show)
    {
        if (!show)
        {
            if (owner)
                Clear();
            return;
        }

        if (character != owner || !root || rig == null || !rig.Source)
        {
            Clear();
            rig = ScoutRig.For(character);
            if (rig == null)
                return;
            Build(character);
        }
        if (!shown || Time.unscaledTime > nextRefresh)
            Refresh(character);

        shown = true;
        bool visible = VRSettings.ShowBody.On;
        if (root.activeSelf != visible)
            root.SetActive(visible);
        Read(character);
        Place();
    }

    /// <summary>Where an arm joins the body the player sees.</summary>
    public static bool TryGetShoulder(int hand, out Vector3 position)
    {
        position = shown && root && root.activeSelf ? Fit(Shoulders[hand]) : default;
        return shown && root && root.activeSelf;
    }

    private static void Build(Character character)
    {
        owner = character;
        root = new GameObject("PeakVR Body");
        Object.DontDestroyOnLoad(root);
        head = character.GetBodypart(BodypartType.Head).transform;
        hiddenHead = CreateJoint("Head", Vector3.zero);
        for (int i = 0; i < 2; i++)
            HiddenArms[i] = CreateJoint("Arm", Vector3.zero);
        if (listening)
            return;
        listening = true;
        RenderPipelineManager.beginCameraRendering += BeforeCamera;
    }

    private static Transform CreateJoint(string name, Vector3 scale)
    {
        Transform joint = new GameObject(name).transform;
        joint.SetParent(root.transform, false);
        joint.localScale = scale;
        return joint;
    }

    /// <summary>Picks up new clothes and changes of looks.</summary>
    private static void Refresh(Character character)
    {
        nextRefresh = Time.unscaledTime + RefreshInterval;
        HideTheBody hide = character.refs.hideTheBody;
        bool added = false;
        foreach (Renderer renderer in character.GetComponentsInChildren<Renderer>(true))
        {
            bool shadow = renderer.shadowCastingMode == ShadowCastingMode.ShadowsOnly
                          || (hide && (renderer.transform.IsChildOf(hide.shadowCaster.transform) || renderer.transform.IsChildOf(hide.shadowCasterHat.transform)));
            // The backpack is only ever switched on when it's in the player's hand.
            if (shadow || renderer is ParticleSystemRenderer or LineRenderer or TrailRenderer || Known.Contains(renderer) || renderer.forceRenderingOff
                || renderer.GetComponentInParent<BackpackOnBackVisuals>(true))
                continue;
            Known.Add(renderer);
            Own.Add(renderer);
            renderer.forceRenderingOff = fromInside;
            AddPiece(renderer);
            added = true;
        }
        if (added)
            Version++;

        foreach ((Renderer source, Renderer copy) in Pieces)
            CopyLook(source, copy);
    }

    private static void AddPiece(Renderer renderer)
    {
        Renderer copy = null;
        if (renderer is SkinnedMeshRenderer skin)
        {
            if (IsUsable(skin) && skin.bones.Any(b => b && !IsHidden(b, out _)))
                copy = CopySkin(skin, root.transform, CopyJoint);
        }
        else if (renderer is MeshRenderer && renderer.TryGetComponent(out MeshFilter mesh) && !IsHidden(renderer.transform, out _))
        {
            Transform joint = CopyJoint(renderer.transform);
            joint.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
            copy = joint.gameObject.AddComponent<MeshRenderer>();
            copy.shadowCastingMode = ShadowCastingMode.Off;
        }
        if (!copy)
            return;
        copy.forceRenderingOff = !fromInside;
        Pieces.Add((renderer, copy));
    }

    private static bool IsUsable(SkinnedMeshRenderer skin) => skin && skin.bones.Length > 0;

    private static bool IsHidden(Transform bone, out Transform replacement)
    {
        replacement = null;
        if (bone.IsChildOf(head))
            replacement = hiddenHead;
        for (int i = 0; i < 2 && !replacement; i++)
        {
            ScoutRig.Arm arm = rig.Arms[i];
            if (bone.IsChildOf(arm.ShoulderPart.transform) || (arm.HasArm && bone.IsChildOf(arm.UpperBone)))
                replacement = HiddenArms[i];
        }
        return replacement;
    }

    private static Transform CopyJoint(Transform bone)
    {
        if (!bone)
            return hiddenHead;
        if (IsHidden(bone, out Transform hidden))
            return hidden;
        if (Copies.TryGetValue(bone, out Transform copy) && copy)
            return copy;
        copy = Copies[bone] = CreateJoint(bone.name, bone.lossyScale);
        Joints.Add(new Joint { Source = bone, Copy = copy, Position = bone.position, Rotation = bone.rotation });
        return copy;
    }

    /// <summary>A second copy of something the scout wears, on other bones.</summary>
    public static SkinnedMeshRenderer CopySkin(SkinnedMeshRenderer source, Transform parent, Func<Transform, Transform> bone)
    {
        var host = new GameObject(source.name);
        host.transform.SetParent(parent, false);
        var copy = host.AddComponent<SkinnedMeshRenderer>();
        copy.sharedMesh = source.sharedMesh;
        copy.bones = source.bones.Select(bone).ToArray();
        copy.updateWhenOffscreen = true;
        copy.shadowCastingMode = ShadowCastingMode.Off;
        CopyLook(source, copy);
        return copy;
    }

    public static void CopyLook(Renderer source, Renderer copy)
    {
        if (!copy)
            return;
        copy.enabled = source && source.enabled && source.gameObject.activeInHierarchy;
        if (!copy.enabled)
            return;
        if (source is SkinnedMeshRenderer from && copy is SkinnedMeshRenderer to && to.sharedMesh != from.sharedMesh)
            to.sharedMesh = from.sharedMesh;
        copy.sharedMaterials = source.sharedMaterials;
    }

    /// <summary>Remembers the scout's pose, so it can be fitted to a newer head position right before drawing.</summary>
    private static void Read(Character character)
    {
        float lowest = float.MaxValue;
        for (int i = 0; i < Joints.Count; i++)
        {
            Joint joint = Joints[i];
            if (!joint.Source)
                continue;
            joint.Source.GetPositionAndRotation(out joint.Position, out joint.Rotation);
            joint.Copy.localScale = joint.Source.lossyScale;
            lowest = Mathf.Min(lowest, joint.Position.y);
            Joints[i] = joint;
        }
        for (int i = 0; i < 2; i++)
            Shoulders[i] = rig.Arms[i].ShoulderPart.transform.position;
        headPosition = head.position;
        middle = (Shoulders[0] + Shoulders[1]) * 0.5f;
        floor = lowest < float.MaxValue ? lowest : middle.y - 1f;
        height = Mathf.Max(middle.y - floor, 0.05f);

        // On a wall the scout already faces the right way, and its legs belong where its feet are.
        bool canTurn = !character.data.isClimbingAnything && !VRClimber.ControlsView;
        turnWeight = Mathf.MoveTowards(turnWeight, canTurn ? 1f : 0f, Time.deltaTime * 4f);
    }

    /// <summary>Lines the body up with the headset.</summary>
    public static void Place()
    {
        if (!shown || !root || !root.activeSelf || !owner)
            return;

        // Knocked over, the body goes wherever it falls.
        float control = Mathf.InverseLerp(0.4f, 0.85f, owner.data.currentRagdollControll);
        Vector3 back = VRBody.Rotation * Vector3.back * (VRSettings.BodyBack.Value * VRRig.Scale);
        behind = back * (FeetShare * control);
        Vector3 wanted = VRBody.ShoulderCenter + back * (1f - FeetShare);
        shift = (wanted - middle).Flat() * control;
        float mine = Mathf.Max(wanted.y - floor, 0.1f);
        float target = Mathf.Min(Mathf.Lerp(height, mine, ShoulderRaise), mine);
        stretch = Mathf.Lerp(1f, Mathf.Clamp(target / height, 0.5f, 1.7f), control);
        // The scout turns with the player's head. Its body should only turn with theirs.
        float twist = Mathf.DeltaAngle(owner.data.lookValues.x, VRBody.Rotation.eulerAngles.y);
        turn = Quaternion.Euler(0f, twist * turnWeight * control, 0f);

        foreach (Joint joint in Joints)
        {
            if (joint.Copy)
                joint.Copy.SetPositionAndRotation(Fit(joint.Position), turn * joint.Rotation);
        }
        // Shrunk to a point, these close the holes where the head and arms were.
        hiddenHead.position = Fit(headPosition);
        for (int i = 0; i < 2; i++)
            HiddenArms[i].position = Fit(Shoulders[i]);
    }

    /// <summary>The feet stay where they are, and everything above them leans over to end up under the player's head.</summary>
    private static Vector3 Fit(Vector3 point)
    {
        float up = point.y - floor;
        Vector3 turned = middle + turn * (point - middle).Flat() + behind + shift * Utils.SmoothStep01(up / height);
        return turned.WithY(floor + up * stretch);
    }

    private static void BeforeCamera(ScriptableRenderContext context, Camera camera)
    {
        if (!shown || !VRSession.Running)
            return;
        bool inside = camera == VRRig.Camera || camera == VRCanvases.Overlay || VRBinoculars.IsLens(camera);
        if (inside != fromInside)
            SetView(inside);
    }

    private static void SetView(bool inside)
    {
        fromInside = inside;
        foreach (Renderer renderer in Own)
        {
            if (renderer)
                renderer.forceRenderingOff = inside;
        }
        foreach ((_, Renderer copy) in Pieces)
        {
            if (copy)
                copy.forceRenderingOff = !inside;
        }
        VRHands.SetVisible(inside);
    }

    /// <summary>Gives the scout back to PEAK, for cutscenes and spectating.</summary>
    private static void Clear()
    {
        foreach (Renderer renderer in Own)
        {
            if (renderer)
                renderer.forceRenderingOff = false;
        }
        Own.Clear();
        Known.Clear();
        Pieces.Clear();
        Joints.Clear();
        Copies.Clear();
        if (root)
            Object.Destroy(root);
        root = null;
        rig = null;
        owner = null;
        shown = false;
        fromInside = true;
    }
}
