using System;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using PeakVR.Common;
using PeakVR.UI;

namespace PeakVR;

public static class PluginInfo
{
    public const string PluginName = "PeakVR";
    public const string PluginGuid = "peakvr";
    public const string PluginVersion = "1.5.0";
}

[BepInPlugin(PluginInfo.PluginGuid, PluginInfo.PluginName, PluginInfo.PluginVersion)]
public class Plugin : BaseUnityPlugin
{
    internal static ManualLogSource Log { get; private set; }

    private void Awake()
    {
        Log = Logger;
        VRSettings.LoadEarly();
        PatchAll();

        ModWarning.Initialize(Config);

        VRFiles.State files = VRFiles.Install();
        PeakVRCore.Create(VRSettings.StartInVR.On && files == VRFiles.State.Ready);
        if (!VRSettings.StartInVR.On)
            return;
        if (files == VRFiles.State.JustInstalled)
            Utils.ShowMessage("PeakVR is installed!\n\nPress OK to close PEAK, then start it again to play in VR.", PeakVRCore.QuitSoon);
        else if (files == VRFiles.State.Failed)
            Utils.ShowMessage("PeakVR couldn't add its VR files to the PEAK_Data folder, so PEAK stays on the monitor.\n\nClose PEAK, check that nothing else is using its folder, and start it again.");
    }

    /// <summary>Patches one class at a time so a PEAK update that breaks one feature doesn't take the rest down.</summary>
    private static void PatchAll()
    {
        var harmony = new Harmony(PluginInfo.PluginGuid);
        foreach (Type type in AccessTools.GetTypesFromAssembly(typeof(Plugin).Assembly))
        {
            try
            {
                harmony.CreateClassProcessor(type).Patch();
            }
            catch (Exception e)
            {
                Log.LogError($"{type.Name} doesn't fit this version of PEAK, so that part of PeakVR is off: {e}");
            }
        }
    }
}
