using TMPro;
using UnityEngine;
using Zorro.Settings;

namespace PeakVR;

/// <summary>
/// The list of what every button and gesture does, on its own tab next to the VR settings. The rows are PEAK's own, with
/// words where the setting would be.
/// </summary>
public static class VRControls
{
    public const SettingsCategory Category = (SettingsCategory)1001;
    public const string TabName = "VR Controls";

    public static readonly ControlRow[] All =
    {
        new("Open This Menu", "Y"),
        new("Walk", "LEFT STICK"),
        new("Turn", "RIGHT STICK"),
        new("Run", "CLICK LEFT STICK, OR SWING YOUR ARMS"),
        new("Jump", "A, OR JUMP FOR REAL"),
        new("Crouch", "B, OR CROUCH FOR REAL"),
        new("Climb", "SQUEEZE A GRIP ON THE ROCK, THEN PULL"),
        new("Slide Down A Wall Or Rope", "CLICK THE LEFT STICK IN AND HOLD IT"),
        new("Swing", "PUSH THE LEFT STICK WHILE YOU HANG"),
        new("Dash While Climbing", "A, AND PUSH THE LEFT STICK TO AIM"),
        new("Pick Up", "SQUEEZE A GRIP WHEN SOMETHING GLOWS"),
        new("Drop Or Throw", "LET GO OF THE GRIP"),
        new("Swap Hands", "GRAB THE ITEM WITH YOUR OTHER HAND"),
        new("Use Item", "TRIGGER ON THE HAND HOLDING IT"),
        new("Use Item Another Way", "TRIGGER ON THE OTHER HAND"),
        new("Eat", "HOLD FOOD TO YOUR MOUTH"),
        new("Open Or Talk To", "SQUEEZE A GRIP, OR POINT AND HOLD X"),
        new("Tool Belt", "LOOK DOWN, THEN GRAB AN ITEM OR LET GO OF ONE"),
        new("Take Backpack Off", "SQUEEZE A GRIP BEHIND YOUR BACK"),
        new("Put Backpack On", "LET GO OF IT BEHIND YOUR BACK"),
        new("Pack An Item", "LET GO OF IT IN A YELLOW BOX"),
        new("Help A Friend Up", "HOLD OUT AN EMPTY HAND AND ITS TRIGGER"),
        new("See Your Stamina", "TURN YOUR WRIST TOWARDS YOU"),
        new("Ping", "CLICK RIGHT STICK")
    };
}

/// <summary>To PEAK this is a setting with a button, only the button is a line of text and there's nothing to save.</summary>
public sealed class ControlRow : ButtonSetting, IExposedSetting
{
    private static GameObject template;

    private readonly string action;
    private readonly string how;

    public ControlRow(string action, string how)
    {
        this.action = action;
        this.how = how;
    }

    public string GetDisplayName() => VRSettings.TextKey(action);
    public string GetCategory() => VRControls.Category.ToString();
    public override string GetButtonText() => how;
    public override void OnClicked(ISettingHandler settingHandler) { }

    public override GameObject GetSettingUICell()
    {
        if (template)
            return template;
        template = new GameObject("PeakVR Control", typeof(RectTransform), typeof(ControlRowCell)) { layer = 5 };
        // Copies stay switched off until they've been filled in.
        template.SetActive(false);
        Object.DontDestroyOnLoad(template);
        return template;
    }
}

public sealed class ControlRowCell : SettingInputUICell
{
    // In PEAK's own menu units.
    private const float Width = 950f;
    private const float Margin = 30f;

    public override void Setup(Setting setting, ISettingHandler settingHandler)
    {
        var rect = (RectTransform)transform;
        rect.anchorMin = new Vector2(1f, 0f);
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(1f, 0.5f);
        rect.anchoredPosition = new Vector2(-Margin, 0f);
        rect.sizeDelta = new Vector2(Width, 0f);

        // The same lettering as the name of the row, on the other side.
        var row = GetComponentInParent<SettingsUICell>(true);
        TextMeshProUGUI text = Instantiate(row.m_text, rect);
        foreach (LocalizedText label in text.GetComponentsInChildren<LocalizedText>(true))
            DestroyImmediate(label);
        RectTransform area = text.rectTransform;
        area.anchorMin = Vector2.zero;
        area.anchorMax = Vector2.one;
        area.pivot = Vector2.one * 0.5f;
        area.anchoredPosition = area.sizeDelta = Vector2.zero;
        text.margin = Vector4.zero;
        text.horizontalAlignment = HorizontalAlignmentOptions.Right;
        text.raycastTarget = false;
        text.text = ((ControlRow)setting).GetButtonText();
        gameObject.SetActive(true);
    }
}
