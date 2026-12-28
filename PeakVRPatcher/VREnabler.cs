using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using Mono.Cecil;

/// <summary>
/// Puts Unity's OpenXR plugin where the engine looks for it. This has to happen before the engine starts up,
/// which is why it is a BepInEx patcher and not part of the mod itself.
/// </summary>
public static class VREnabler
{
    /// <summary>The mod reads this to tell the player when the game has to be restarted once.</summary>
    public const string RestartFlag = "PEAKVR_NEEDS_RESTART";

    private static readonly ManualLogSource Log = Logger.CreateLogSource("PeakVR Patcher");

    public static IEnumerable<string> TargetDLLs { get; } = new string[0];

    public static void Patch(AssemblyDefinition assembly) { }

    public static void Initialize()
    {
        Assembly self = Assembly.GetExecutingAssembly();
        string dataPath = Path.GetFullPath(Path.Combine(Paths.ManagedPath, ".."));
        bool installed = false;
        foreach (string name in self.GetManifestResourceNames())
        {
            string target = Path.Combine(dataPath, name.Replace('/', Path.DirectorySeparatorChar));
            try
            {
                installed |= Install(self, name, target);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Log.LogError($"Could not write {target}: {e.Message}");
            }
        }

        if (!installed) return;
        Environment.SetEnvironmentVariable(RestartFlag, "1");
        Log.LogInfo("Installed the VR plugin files.");
    }

    private static bool Install(Assembly self, string name, string target)
    {
        using Stream stream = self.GetManifestResourceStream(name);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        byte[] wanted = buffer.ToArray();
        if (File.Exists(target) && new FileInfo(target).Length == wanted.Length && File.ReadAllBytes(target).SequenceEqual(wanted)) return false;
        Directory.CreateDirectory(Path.GetDirectoryName(target));
        File.WriteAllBytes(target, wanted);
        return true;
    }
}
