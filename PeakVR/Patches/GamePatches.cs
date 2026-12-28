using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using PeakVR.Game;
using PeakVR.UI;
using PeakVR.XR;
using UnityEngine;

namespace PeakVR.Patches;

[HarmonyPatch(typeof(MainCameraMovement))]
internal static class CameraPatches
{
    [HarmonyPrefix, HarmonyPatch(nameof(MainCameraMovement.CharacterCam))]
    private static bool CharacterCam(MainCameraMovement __instance)
    {
        if (!VRSession.Running || !Character.localCharacter)
            return true;
        VRRig.Attach(__instance.cam.cam);
        VRRig.FollowBody(Character.localCharacter);
        return false;
    }

    [HarmonyPostfix, HarmonyPatch(nameof(MainCameraMovement.Spectate))]
    private static void Spectate(MainCameraMovement __instance)
    {
        if (!VRSession.Running)
            return;
        Vector3 position = __instance.transform.position;
        float heading = __instance.transform.eulerAngles.y;
        VRRig.Attach(__instance.cam.cam);
        // The heading comes from the player's own head here, so following it would spin the view.
        VRRig.FollowPose(position, heading, spectating: true, followHeading: false);
    }

    [HarmonyPrefix, HarmonyPatch(nameof(MainCameraMovement.OverrideCam))]
    private static bool OverrideCam(MainCameraMovement __instance)
    {
        if (!VRSession.Running)
            return true;

        CameraOverride view = __instance.cam.camOverride;
        VRRig.Attach(__instance.cam.cam);
        if (view is CameraOverride_Binoculars && Character.localCharacter)
        {
            // Stay in your own body and look through a lens, rather than having your head moved to the binoculars.
            VRRig.FollowBody(Character.localCharacter);
            VRBinoculars.Show(view.fov);
        }
        else
        {
            VRRig.FollowPose(view.transform.position, view.transform.eulerAngles.y, spectating: false);
        }
        return false;
    }

}

[HarmonyPatch(typeof(CharacterMovement), nameof(CharacterMovement.CameraLook))]
internal static class LookPatch
{
    private static bool Prefix(CharacterMovement __instance)
    {
        Character character = __instance.character;
        if (!VRSession.Running || !character.IsLocal)
            return true;

        Vector3 forward = VRRig.HeadRotation * Vector3.forward;
        // Looking straight up or down, the top of the head shows the heading better than the face does.
        Vector3 flat = Mathf.Abs(forward.y) > 0.95f ? VRRig.HeadRotation * Vector3.up * -Mathf.Sign(forward.y) : forward;
        float heading = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
        // Other players blend this value, so it must never jump from 359 back to 0.
        character.data.lookValues.x += Mathf.DeltaAngle(character.data.lookValues.x, heading);
        character.data.lookValues.y = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(forward.y, -1f, 1f)) * Mathf.Rad2Deg, -85f, 85f);
        character.RecalculateLookDirections();
        return false;
    }
}

[HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.Sample))]
internal static class InputPatch
{
    private static void Postfix(CharacterInput __instance, bool playerMovementActive)
    {
        Character character = Character.localCharacter;
        if (!VRSession.Running || !character || character.input != __instance)
            return;
        // PEAK reads the interact button even while a wheel is open, because letting go of it is what picks a slice.
        VRInteraction.ApplyTo(__instance);
        if (playerMovementActive)
        {
            VRLocomotion.ApplyTo(character, __instance);
            HelpingHand.ApplyTo(character, __instance);
            VRItems.ApplyTo(character, __instance);
            VRClimber.ApplyTo(character, __instance);
        }
        // Last, so walking around the room isn't mistaken for the stick. A menu can't stop the player from doing it either.
        VRRig.WalkAfterPlayer(character, __instance);
    }
}

/// <summary>While the hands are climbing, PEAK's stick climbing has to stay out of the way.</summary>
[HarmonyPatch]
internal static class ClimbingPatch
{
    private static IEnumerable<MethodBase> TargetMethods() => new MethodBase[]
    {
        AccessTools.Method(typeof(CharacterClimbing), nameof(CharacterClimbing.Update)),
        AccessTools.Method(typeof(CharacterClimbing), nameof(CharacterClimbing.FixedUpdate)),
        AccessTools.Method(typeof(CharacterRopeHandling), nameof(CharacterRopeHandling.Update)),
        AccessTools.Method(typeof(CharacterRopeHandling), nameof(CharacterRopeHandling.FixedUpdate)),
        AccessTools.Method(typeof(CharacterVineClimbing), nameof(CharacterVineClimbing.Update)),
        AccessTools.Method(typeof(CharacterVineClimbing), nameof(CharacterVineClimbing.FixedUpdate))
    }.Where(m => m != null);

    private static bool Prefix(MonoBehaviour __instance) =>
        !VRSession.Running || !VRSettings.HandClimbing || !Character.localCharacter
        || __instance.gameObject != Character.localCharacter.gameObject;
}

/// <summary>Lets other players see your own rope swing with you on it.</summary>
[HarmonyPatch(typeof(RopeSyncer), nameof(RopeSyncer.GetDataToWrite))]
internal static class RopePatch
{
    private static void Postfix(RopeSyncer __instance, RopeSyncData __result)
    {
        if (VRSession.Running)
            RopeSwing.Bend(__instance.rope, __result);
    }
}

[HarmonyPatch(typeof(Interaction), nameof(Interaction.DoInteractableRaycasts))]
internal static class InteractionPatch
{
    private static bool Prefix(ref IInteractible interactableResult, float overrideDistance, out bool __state)
    {
        __state = false;
        if (!VRAim.Available)
            return true;
        if (overrideDistance == -1f && VRInteraction.TryFindTouched(Character.localCharacter, out IInteractible touched))
        {
            interactableResult = touched;
            return false;
        }
        __state = VRAim.Begin();
        return true;
    }

    private static void Postfix(ref IInteractible interactableResult, float overrideDistance, bool __state)
    {
        if (!VRSession.Running || interactableResult == null)
            return;
        bool pointedAt = __state && overrideDistance == -1f;
        if (VRInteraction.IsClimbable(interactableResult) || (pointedAt && VRInteraction.NeedsTouch(interactableResult)))
            interactableResult = null;
    }

    private static void Finalizer(bool __state)
    {
        if (__state)
            VRAim.End();
    }
}

[HarmonyPatch]
internal static class ItemAimPatch
{
    private static IEnumerable<MethodBase> TargetMethods() => new MethodBase[]
    {
        AccessTools.Method(typeof(RopeShooter), nameof(RopeShooter.OnPrimaryFinishedCast)),
        AccessTools.Method(typeof(RopeShooter), nameof(RopeShooter.WillAttach)),
        AccessTools.Method(typeof(VineShooter), nameof(VineShooter.OnPrimaryFinishedCast)),
        AccessTools.Method(typeof(VineShooter), nameof(VineShooter.WillAttach)),
        AccessTools.Method(typeof(RopeTier), nameof(RopeTier.Update)),
        AccessTools.Method(typeof(Constructable), nameof(Constructable.Update)),
        AccessTools.Method(typeof(Constructable), nameof(Constructable.TryUpdatePreview)),
        AccessTools.Method(typeof(Action_RaycastDart), nameof(Action_RaycastDart.FireDart)),
        AccessTools.Method(typeof(CharacterItems), nameof(CharacterItems.UpdateClimbingSpikeUse)),
        AccessTools.Method(typeof(Action_LaunchPlayer), nameof(Action_LaunchPlayer.RunAction)),
        AccessTools.Method(typeof(Peak.Action_RaycastSpawnSomething), nameof(Peak.Action_RaycastSpawnSomething.FixedUpdate)),
        AccessTools.Method(typeof(Peak.Action_RaycastSpawnSomething), nameof(Peak.Action_RaycastSpawnSomething.RunAction)),
        AccessTools.Method(typeof(Peak.LookWithCamera), nameof(Peak.LookWithCamera.LateUpdate))
    }.Where(m => m != null);

    private static void Prefix(out bool __state) => __state = VRAim.Begin();

    private static void Finalizer(bool __state)
    {
        if (__state)
            VRAim.End();
    }
}

[HarmonyPatch(typeof(CharacterItems))]
internal static class HeldItemPatches
{
    private static bool IsVRPlayer(CharacterItems items) => VRSession.Running && VRRig.InBody && items.character.IsLocal;

    private static bool IsInRealHand(CharacterItems items) => IsVRPlayer(items) || ScoutArms.HoldsItemFor(items.character);

    /// <summary>PEAK bolts the scout's hands to the item. In a real hand, the joint would drag the body along.</summary>
    [HarmonyPrefix, HarmonyPatch(nameof(CharacterItems.AttachItem))]
    private static bool AttachItem(CharacterItems __instance) => !IsInRealHand(__instance);

    [HarmonyPrefix, HarmonyPatch(nameof(CharacterItems.HoldItem))]
    private static bool HoldItem(CharacterItems __instance) => !IsInRealHand(__instance);

    /// <summary>
    /// PEAK snaps the whole scout into a new pose for a few steps whenever it takes something in hand, which jolts the
    /// body and the view with it. A real hand is already where it should be.
    /// </summary>
    [HarmonyPrefix, HarmonyPatch(nameof(CharacterItems.Equip))]
    private static bool Equip(CharacterItems __instance, Item item, ref Item __result)
    {
        if (!item || !IsVRPlayer(__instance))
            return true;
        CharacterData data = __instance.character.data;
        __result = data.currentItem;
        __instance.pressedDrop = false;
        if (data.currentItem)
            __instance.UnAttachEquippedItem();
        data.currentItem = item;
        item.holderCharacter = __instance.character;
        item.SetState(ItemState.Held, __instance.character);
        data.sinceItemAttach = 0f;
        return false;
    }
}
