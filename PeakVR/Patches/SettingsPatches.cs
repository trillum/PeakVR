using System.Linq;
using HarmonyLib;
using PeakVR.UI;
using UnityEngine;
using Zorro.Settings;

namespace PeakVR.Patches;

[HarmonyPatch(typeof(GameHandler), nameof(GameHandler.Awake))]
internal static class RegisterSettingsPatch
{
    private static bool registered;

    private static void Postfix(GameHandler __instance)
    {
        if (registered || __instance.SettingsHandler == null)
            return;
        registered = true;
        VRSettings.Register(__instance.SettingsHandler);
        if (LocalizedText.MAIN_TABLE != null)
            VRSettings.AddText(LocalizedText.MAIN_TABLE);
    }
}

[HarmonyPatch(typeof(LocalizedText), nameof(LocalizedText.LoadMainTable))]
internal static class SettingsTextPatch
{
    private static void Postfix() => VRSettings.AddText(LocalizedText.MAIN_TABLE);
}

/// <summary>Adds the VR tabs by copying one of PEAK's own, so they look and behave exactly like the rest.</summary>
[HarmonyPatch(typeof(SharedSettingsMenu), nameof(SharedSettingsMenu.OnEnable))]
internal static class SettingsTabPatch
{
    private static void Prefix(SharedSettingsMenu __instance)
    {
        SettingsScroller.AddTo((RectTransform)__instance.m_settingsContentParent);
        AddTab(__instance, VRSettings.Category, "VR");
        AddTab(__instance, VRControls.Category, VRControls.TabName.ToUpperInvariant());
    }

    private static void AddTab(SharedSettingsMenu menu, SettingsCategory category, string name)
    {
        SettingsTABSButton[] tabs = menu.m_tabs.GetComponentsInChildren<SettingsTABSButton>(true);
        if (tabs.Length == 0 || tabs.Any(t => t.category == category))
            return;

        SettingsTABSButton last = tabs[tabs.Length - 1];
        SettingsTABSButton tab = Object.Instantiate(last, last.transform.parent);
        // After the last tab, but before the arrows that follow them.
        tab.transform.SetSiblingIndex(last.transform.GetSiblingIndex() + 1);
        tab.name = name;
        tab.category = category;
        tab.Selected = false;
        foreach (LocalizedText label in tab.GetComponentsInChildren<LocalizedText>(true))
            Object.DestroyImmediate(label);
        tab.text.text = name;
        // PEAK's tab bar collects its buttons in Start, so only add it by hand if that already happened.
        if (menu.m_tabs.buttons.Count > 0)
            menu.m_tabs.AddButton(tab);
    }
}

[HarmonyPatch(typeof(SharedSettingsMenu), nameof(SharedSettingsMenu.ShowSettings))]
internal static class SettingsScrollPatch
{
    private static void Prefix(SharedSettingsMenu __instance)
    {
        if (__instance.m_settingsContentParent.parent.TryGetComponent(out SettingsScroller scroller))
            scroller.ToTop();
    }
}
