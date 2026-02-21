// // VRPatcher, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null
// // VRPatcher.VREnabler
//
// using System;
// using System.Collections.Generic;
// using System.Diagnostics;
// using System.IO;
// using System.Reflection;
// using BepInEx;
// using BepInEx.Logging;
// using Mono.Cecil;
// using Windows;
//
// public static class VREnabler
// {
//     private static readonly ManualLogSource Logger = new ManualLogSource("PeakVRPatcher");
//
//     internal static string ManagedPath => Paths.ManagedPath;
//     internal static string PluginsPath => Path.Combine(Paths.ManagedPath, "../Plugins");
//
//     [Obsolete("Should not be used!", true)]
//     public static IEnumerable<string> TargetDLLs { get; } = new string[0];
//
//     public static void Initialize()
//     {
//         Process.GetCurrentProcess().Exited += Cleanup;
//         CopyVRDLLs();
//         CopyGGM();
//     }
//
//     private static void CopyVRDLLs()
//     {
//         string pluginsPath = Path.Combine(PluginsPath, "x86_64");
//         if (!Directory.Exists(pluginsPath))
//         {
//             pluginsPath = PluginsPath;
//         }
//
//         if (!Directory.Exists(pluginsPath))
//         {
//             Directory.CreateDirectory(pluginsPath);
//         }
//
//         Assembly executingAssembly = Assembly.GetExecutingAssembly();
//         string assemblyName = executingAssembly.GetName().Name;
//
//         string[] dllsToCopy = new string[]
//         {
//             "AudioPluginOculusSpatializer.dll",
//             "openvr_api.dll",
//             "OVRGamepad.dll",
//             "OVRPlugin.dll"
//         };
//
//         foreach (string dllName in dllsToCopy)
//         {
//             string destinationPath = Path.Combine(pluginsPath, dllName);
//
//             // Skip if DLL already exists
//             if (File.Exists(destinationPath))
//                 continue;
//
//             // Copy from embedded resources
//             string resourcePath = $"{assemblyName}.Plugins.{dllName}";
//             using (Stream resourceStream = executingAssembly.GetManifestResourceStream(resourcePath))
//             {
//                 if (resourceStream != null)
//                 {
//                     using (FileStream fileStream = new FileStream(
//                                destinationPath,
//                                FileMode.Create,
//                                FileAccess.Write))
//                     {
//                         resourceStream.CopyTo(fileStream);
//                     }
//                 }
//             }
//         }
//         
//         Logger.LogInfo("copied plugins...");
//     }
//
//     private static void CopyGGM()
//     {
//         string destinationPath = Path.Combine(ManagedPath, "../globalgamemanagers");
//         string destinationPath2 = Path.Combine(ManagedPath, "../globalgamemanagers.old");
//         
//         if (File.Exists(destinationPath2))
//             File.Delete(destinationPath2);
//
//         File.Move(destinationPath, destinationPath + ".old");
//
//         Assembly executingAssembly = Assembly.GetExecutingAssembly();
//         string assemblyName = executingAssembly.GetName().Name;
//
//         string resourcePath = $"{assemblyName}.globalgamemanagers";
//         using (Stream resourceStream = executingAssembly.GetManifestResourceStream(resourcePath))
//         {
//             if (resourceStream != null)
//             {
//                 using (FileStream fileStream = new FileStream(
//                            destinationPath,
//                            FileMode.Create,
//                            FileAccess.Write))
//                 {
//                     resourceStream.CopyTo(fileStream);
//                 }
//             }
//         }
//         Logger.LogInfo("Successfully copied global gamemanagers");
//     }
//
//     private static void Cleanup(object sender, EventArgs e)
//     {
//         return;
//         string destinationPath1 = Path.Combine(ManagedPath, "../globalgamemanagers");
//         string destinationPath2 = Path.Combine(ManagedPath, "../globalgamemanagers.old");
//
//         if (File.Exists(destinationPath1))
//             File.Delete(destinationPath1);
//
//         File.Move(destinationPath2, destinationPath1);
//         
//         Logger.LogInfo("cleanup finished");
//     }
//
//     [Obsolete("Should not be used!", true)]
//     public static void Patch(AssemblyDefinition ad)
//     {
//     }
// }