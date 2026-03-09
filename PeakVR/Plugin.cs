using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using BepInEx;
using BepInEx.Logging;
using PeakVR.XR;
using PeakVR.XR.Testing;
using Unity.XR.OpenVR;
using UnityEngine;
using UnityEngine.XR.Management;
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
        internal static ManualLogSource logger = Utils.CreateLogSource("PeakVR");

        public static string ModFolderPath { get; private set; }

        private void Awake()
        {
            ModFolderPath = Path.GetDirectoryName(Assembly.GetAssembly(typeof(Plugin)).Location);
            ModConfig.Init();

            Logger.LogInfo("Initializing PeakVR...");

            Harmony.CreateAndPatchAll(Assembly.GetExecutingAssembly());
            PeakVRCore.Create();

            Controllers.Init();

            var go = new GameObject("PeakVR_InputDebugManager");
            go.AddComponent<VRInputDebug>();
            DontDestroyOnLoad(go);
            
            // check for patcher plugin
            // if patcher plugin doesnt exist then ask to restart and crash
            var fileName = Path.GetFileName(Assembly.GetExecutingAssembly().Location);
            if (!File.Exists(Path.Join(BepInEx.Paths.PatcherPluginPath, fileName)))
            {
                File.Copy(Assembly.GetExecutingAssembly().Location,
                    Path.Join(BepInEx.Paths.PatcherPluginPath,
                        fileName));
                
                const uint MB_OK = 0x00000000;
                const uint MB_ICONINFORMATION = 0x00000040;
                const uint MB_SYSTEMMODAL = 0x00001000;
                Utils.MessageBox(
                    IntPtr.Zero,
                    "PeakVR has successfully installed the patcher plugin.\n\nRestart the game to activate it.",
                    "PeakVR by trillum",
                    MB_OK | MB_ICONINFORMATION | MB_SYSTEMMODAL
                );
                
                Application.Quit();
                Environment.Exit(-1);
            }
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


    public static class PatcherPlugin
    {
        static string _gameRoot = BepInEx.Paths.GameRootPath;

        public static void Patch()
        {
            if (!RequiredFilesExist())
            {
                AddFiles(); 
            }
        }

        static bool RequiredFilesExist()
        {
            var assembly = Assembly.GetExecutingAssembly(); // Or any other assembly
            string targetNamespace = "PeakVR.Resources.Peak_Data";

            var resources = assembly.GetManifestResourceNames()
                .Where(r => r.StartsWith(targetNamespace + "."))
                .ToList();

            foreach (var res in resources)
            {
                var path = GetPeakDataRelativePath(res, targetNamespace);

                if (!File.Exists(Path.Join(_gameRoot, path)))
                {
                    return false;
                }
            }

            return true;
        }

        static void AddFiles()
        {
            var assembly = Assembly.GetExecutingAssembly(); // Or any other assembly
            string targetNamespace = "PeakVR.Resources.Peak_Data";

            var resources = assembly.GetManifestResourceNames()
                .Where(r => r.StartsWith(targetNamespace + "."))
                .ToList();

            foreach (var res in resources)
            {
                byte[] packageBinary = Utils.GetResource(res);
                string path = GetPeakDataRelativePath(res, targetNamespace);

                if (packageBinary == null)
                {
                    Plugin.logger.LogFatal($"Failed to load {res}");
                    return;
                }

                string fullPath = Path.Join(_gameRoot, path);
                string directoryPath = Path.GetDirectoryName(fullPath);
                if (string.IsNullOrEmpty(directoryPath))
                {
                    Plugin.logger.LogFatal($"Failed to resolve output directory for {res}");
                    return;
                }

                Directory.CreateDirectory(directoryPath);
                File.WriteAllBytes(fullPath, packageBinary);
            }
        }

        static string GetPeakDataRelativePath(string resourceName, string targetNamespace)
        {
            string prefix = targetNamespace + ".";
            if (!resourceName.StartsWith(prefix, StringComparison.Ordinal))
            {
                throw new ArgumentException($"Unexpected resource name: {resourceName}", nameof(resourceName));
            }

            string relativeName = resourceName.Substring(prefix.Length);
            string[] parts = relativeName.Split('.');
            if (parts.Length < 2)
            {
                throw new InvalidOperationException($"Embedded resource path is malformed: {resourceName}");
            }

            string fileName = $"{parts[^2]}.{parts[^1]}";
            if (parts.Length == 2)
            {
                return fileName;
            }

            return Path.Combine(Path.Combine(parts.Take(parts.Length - 2).ToArray()), fileName);
        }
    }
}
