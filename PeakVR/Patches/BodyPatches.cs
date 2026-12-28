using HarmonyLib;
using PeakVR.Game;
using PeakVR.XR;
using UnityEngine;

namespace PeakVR.Patches;

/// <summary>Gives VR players' scouts their real arms. Also runs on flat screens, so those players can see them.</summary>
[HarmonyPatch(typeof(CharacterAnimations), nameof(CharacterAnimations.ConfigureIK))]
internal static class ArmPatches
{
    private static void Postfix(CharacterAnimations __instance)
    {
        if (ScoutArms.TryGet(__instance.character, out ScoutArms arms))
            arms.ApplyPose();
    }
}

/// <summary>
/// Poses that get in the way of a real body. Empty-handed scouts slouch with bent knees, which feels like a crouch from the
/// inside, and reaching out for a friend would fight the hand the player is already holding out.
/// </summary>
[HarmonyPatch(typeof(CharacterAnimations))]
internal static class PosePatches
{
    [HarmonyPostfix, HarmonyPatch(nameof(CharacterAnimations.Update))]
    private static void Update(CharacterAnimations __instance)
    {
        if (!ScoutArms.IsInVR(__instance.character))
            return;
        Animator animator = __instance.character.refs.animator;
        animator.SetFloat(__instance.AN_IDLE, __instance.holdingItemIdleIndex);
        animator.SetBool(__instance.AN_REACH, false);
        animator.SetBool(__instance.AN_HELP, false);
        if (VRSession.Running && __instance.character.IsLocal)
            WalkLegs(__instance, animator);
    }

    /// <summary>PEAK swings the legs as far as the stick is pushed, which for a real step is hardly at all.</summary>
    private static void WalkLegs(CharacterAnimations animations, Animator animator)
    {
        Vector2 legs = VRRig.Legs;
        var shown = new Vector2(animator.GetFloat(animations.AN_INPUTX), animator.GetFloat(animations.AN_INPUTY));
        if (legs.magnitude < 0.05f || legs.magnitude <= shown.magnitude)
            return;
        animator.SetFloat(animations.AN_INPUTX, legs.x);
        animator.SetFloat(animations.AN_INPUTY, legs.y);
    }

    [HarmonyPostfix, HarmonyPatch(nameof(CharacterAnimations.ReachIK))]
    private static void ReachIK(CharacterAnimations __instance, ref bool __result) => __result &= !ScoutArms.IsInVR(__instance.character);
}

/// <summary>Helping a friend up takes a trigger and a hand held out, instead of only a trigger.</summary>
[HarmonyPatch(typeof(CharacterGrabbing))]
internal static class HelpingHandPatches
{
    private static bool IsOurs(CharacterGrabbing grabbing) => VRSession.Running && VRRig.InBody && grabbing.character && grabbing.character.IsLocal;

    [HarmonyPrefix, HarmonyPatch(nameof(CharacterGrabbing.Update))]
    private static void Update(CharacterGrabbing __instance)
    {
        if (!IsOurs(__instance) || __instance.isKickMode)
            return;
        CharacterData data = __instance.character.data;
        data.sincePressReach = HelpingHand.Reaching ? 0f : Mathf.Max(data.sincePressReach, 1f);
    }

    /// <summary>PEAK's scouts need both hands for an item. A real one has a hand to spare.</summary>
    [HarmonyPostfix, HarmonyPatch(nameof(CharacterGrabbing.CanGrab))]
    private static void CanGrab(CharacterGrabbing __instance, ref bool __result) => __result |= IsOurs(__instance) && HelpingHand.Reaching;
}

/// <summary>PEAK hides your own backpack from you. In VR you can hold it in front of your face.</summary>
[HarmonyPatch(typeof(BackpackOnBackVisuals), nameof(BackpackOnBackVisuals.SetViewActive))]
internal static class BackpackViewPatch
{
    private static void Prefix(BackpackOnBackVisuals __instance, ref bool active) => active |= VRBackpack.IsShowing(__instance);
}

/// <summary>The same goes for what's inside it. This hides it in a way that can be undone.</summary>
[HarmonyPatch(typeof(Item), nameof(Item.HideRenderers))]
internal static class BackpackContentsPatch
{
    private static bool Prefix(Item __instance)
    {
        if (!VRSession.Running)
            return true;
        VRBackpack.SetVisible(__instance, false);
        return false;
    }
}

/// <summary>
/// PEAK makes your own body see-through, because on a monitor it would only get in the way. In VR it's kept solid, and
/// <see cref="VRAvatar"/> decides which cameras see it. The shadow stays as it was.
/// </summary>
[HarmonyPatch(typeof(HideTheBody))]
internal static class OwnBodyPatch
{
    private static bool IsOwn(HideTheBody body) =>
        VRSession.Running && VRRig.InBody && !body.isDummy && body.character && body.character == Character.localCharacter;

    [HarmonyPrefix, HarmonyPatch(nameof(HideTheBody.Update))]
    private static bool Update(HideTheBody __instance)
    {
        if (!IsOwn(__instance))
            return true;
        if (!__instance.isShowing || !__instance.shadowCaster.activeSelf)
            __instance.Toggle(true);
        return false;
    }

    [HarmonyPostfix, HarmonyPatch(nameof(HideTheBody.Toggle))]
    private static void Toggle(HideTheBody __instance)
    {
        if (!IsOwn(__instance))
            return;
        __instance.shadowCaster.SetActive(true);
        __instance.shadowCasterHat.SetActive(true);
    }
}

/// <summary>Skeletons have a cut-down model for yourself. A mirror should show all of the bones.</summary>
[HarmonyPatch(typeof(CustomizationRefs), nameof(CustomizationRefs.SetSkeleton))]
internal static class OwnSkeletonPatch
{
    private static void Prefix(ref bool isLocal) => isLocal &= !VRSession.Running;
}
