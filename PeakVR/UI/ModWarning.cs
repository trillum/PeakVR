using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using PeakVR.Game;
using UnityEngine;
using Zorro.UI.Modal;

namespace PeakVR.UI;

/// <summary>PeakVR changes a lot of PEAK, so other mods may not get along with it. Says so once, in PEAK's own pop-up.</summary>
internal static class ModWarning
{
    private const int MostNames = 6;
    /// <summary>Lets the title menu settle first.</summary>
    private const float Delay = 1.5f;

    private static ConfigEntry<string> ignored;
    private static List<BepInEx.PluginInfo> others;
    private static bool done;
    private static float nextLook;
    private static float menuSince = -1f;

    public static void Initialize(ConfigFile config) =>
        ignored = config.Bind("Warnings", "IgnoredMods", "", "The other mods you told PeakVR not to warn about. Clear this to be warned again.");

    public static void Tick()
    {
        if (done || Time.unscaledTime < nextLook)
            return;
        nextLook = Time.unscaledTime + 0.5f;

        // Every other plugin has been loaded by the time there's a menu.
        if (!UnityEngine.Object.FindFirstObjectByType<MainMenuPageHandler>() || VRScreenEffects.IsLoading || Modal.IsOpen)
        {
            menuSince = -1f;
            return;
        }
        if (menuSince < 0f)
            menuSince = Time.unscaledTime;
        if (Time.unscaledTime - menuSince < Delay)
            return;

        done = true;
        others = Chainloader.PluginInfos.Values.Where(p => p.Metadata.GUID != PluginInfo.PluginGuid).OrderBy(p => p.Metadata.Name).ToList();
        string key = string.Join(";", others.Select(p => p.Metadata.GUID).OrderBy(g => g, StringComparer.Ordinal));
        if (others.Count == 0 || ignored.Value == key)
            return;

        Plugin.Log.LogWarning("Other mods are installed, which may not work together with PeakVR: " + string.Join(", ", others.Select(p => p.Metadata.Name)));
        string names = string.Join(", ", others.Take(MostNames).Select(p => p.Metadata.Name));
        if (others.Count > MostNames)
            names += $" and {others.Count - MostNames} more";
        Modal.OpenModal(
            new DefaultHeaderModalOption("OTHER MODS FOUND", $"These may not work together with PeakVR: {names}.\nIf something looks or feels broken, try playing without them first."),
            new ModalButtonsOption(new[]
            {
                new ModalButtonsOption.Option("OK", null),
                new ModalButtonsOption.Option("DON'T SHOW AGAIN", () => ignored.Value = key)
            }));
    }
}
