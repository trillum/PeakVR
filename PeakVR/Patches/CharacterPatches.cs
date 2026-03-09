using System.Reflection;
using HarmonyLib;
using PeakVR.Game;
using PeakVR.XR;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PeakVR.Patches
{
    public class CharacterPatches
    {
        [HarmonyPatch(typeof(CharacterMovement), "CameraLook")]
        class CameraLookPatch
        {
            static MethodInfo recalcMethod;

            static bool Prefix(object __instance)
            {
                if (recalcMethod == null)
                {
                    recalcMethod = typeof(Character)
                        .GetMethod("RecalculateLookDirections", BindingFlags.Instance | BindingFlags.NonPublic);
                }

                var character = (Character)AccessTools
                    .Field(__instance.GetType(), "character")
                    .GetValue(__instance);

                Vector3 euler = Hmd.GetRotation().eulerAngles;

                float yaw = euler.y;

                // Convert pitch from 0-360 to -180 to 180
                float pitch = euler.x;
              //  pitch = -pitch;
                
                if (pitch > 180f) pitch -= 360f;
               // pitch = Mathf.Clamp(pitch, -85f, 85f);

                // Set your own yaw/pitch directly
                character.data.lookValues.x = yaw; // yaw
                character.data.lookValues.y = pitch; // pitch

                recalcMethod?.Invoke(character, null);

                return false; // Skip original input processing
            }
        }
    }
}