using System;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;

namespace PeakVR.Common;

/// <summary>
/// Unity only looks for headset support inside PEAK_Data, and only while the game starts. The mod carries those files
/// itself and puts them there, so installing it is just a matter of dropping one folder into BepInEx.
/// </summary>
internal static class VRFiles
{
    private const string Prefix = "PEAK_Data/";

    public enum State { Ready, JustInstalled, Failed }

    public static State Install()
    {
        string data = Path.GetFullPath(Path.Combine(Paths.ManagedPath, ".."));
        Assembly mod = typeof(VRFiles).Assembly;
        var state = State.Ready;
        foreach (string name in mod.GetManifestResourceNames().Where(n => n.StartsWith(Prefix)))
        {
            string target = Path.Combine(data, name.Substring(Prefix.Length).Replace('/', Path.DirectorySeparatorChar));
            try
            {
                if (Write(mod, name, target) && state == State.Ready)
                    state = State.JustInstalled;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Plugin.Log.LogError($"Could not write {target}: {e.Message}");
                state = State.Failed;
            }
        }
        if (state == State.JustInstalled)
            Plugin.Log.LogInfo("Added the VR files to PEAK_Data. PEAK has to start again before it can use them.");
        return state;
    }

    private static bool Write(Assembly mod, string name, string target)
    {
        using Stream stream = mod.GetManifestResourceStream(name);
        using var buffer = new MemoryStream();
        stream!.CopyTo(buffer);
        byte[] wanted = buffer.ToArray();
        if (File.Exists(target) && new FileInfo(target).Length == wanted.Length && File.ReadAllBytes(target).SequenceEqual(wanted))
            return false;

        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        // An older version may be in use right now. Windows won't overwrite it, but it does let it be moved out of the way.
        string old = target + ".old";
        if (File.Exists(old))
            File.Delete(old);
        if (File.Exists(target))
            File.Move(target, old);
        File.WriteAllBytes(target, wanted);
        return true;
    }
}
