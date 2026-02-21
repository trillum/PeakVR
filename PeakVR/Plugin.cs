using System;
using System.Collections;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using PeakVR.XR;
using PeakVR.XR.Testing;
using Unity.XR.OpenVR;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using Valve.VR;
using HarmonyLib;
using PeakVR.Common;
using PeakVR.Game;

namespace PeakVR
{
    public static class PluginInfo
    {
        public const string PluginName = "PeakVR";
        public const string PluginGuid = "peakvr";
        public const string PluginVersion = "1.0.0";
    }

    [BepInPlugin(PluginInfo.PluginGuid, PluginInfo.PluginName, PluginInfo.PluginVersion)]
    public class Plugin : BaseUnityPlugin
    {
        internal static ManualLogSource Log;
        
        public static string ModFolderPath { get; private set; }

        private void Awake()
        {
            Log = Logger;
            ModFolderPath = Path.GetDirectoryName(Assembly.GetAssembly(typeof(Plugin)).Location);
            ModConfig.Init();

            Logger.LogInfo("Initializing PeakVR...");
            
            Harmony.CreateAndPatchAll(Assembly.GetExecutingAssembly());
            PeakVRCore.Create();
            
            var go = new GameObject("PeakVR_InputDebugManager");
            go.AddComponent<VRInputDebug>();
            DontDestroyOnLoad(go);
        }

        private void Start()
        {
            // if (ModConfig.ShowDebugInfo.Value)
            // {
            //     var go = new GameObject("PeakVR_InputDebugManager");
            //     go.AddComponent<VRInputDebug>();
            // }
        }
    }
}