using System;
using System.Collections.Generic;
using System.Linq;
using PeakVR.XR;
using Unity.Mathematics;
using UnityEngine.Localization;
using Zorro.Settings;

namespace PeakVR;

public enum PlayPosition { Standing, Seated }
public enum MoveInput { Both, Physical, Button }
public enum ClimbStyle { Hands, Classic }
public enum GripStyle { Hold, Toggle }
public enum TurnStyle { Snap, Smooth, Off }
public enum MoveDirection { Head, Hand }
public enum HandChoice { Right, Left }
public enum HudPlace { Wrist, Floating }
public enum HoldPlace { Anywhere, Marked }
public enum SwitchStyle { Belt, BeltOrStick }
public enum GrabReach { Far, Touch }

/// <summary>
/// Everything on the VR tab. These are ordinary PEAK settings, so the game draws, saves and loads them itself.
/// PEAK saves by class, which is why each option is its own type.
/// </summary>
public static class VRSettings
{
    /// <summary>The settings tab's category. PEAK compares categories as text, so any unused number works.</summary>
    public const SettingsCategory Category = (SettingsCategory)1000;

    public static readonly VRStartSetting StartInVR = new();
    public static readonly VRPositionSetting Position = new();
    public static readonly VRHeightSetting HeightAdjust = new();
    public static readonly VRClimbSetting Climbing = new();
    public static readonly VRWeightSetting Weight = new();
    public static readonly VRGripSetting Grip = new();
    public static readonly VRSolidSetting SolidHands = new();
    public static readonly VRCrouchSetting Crouching = new();
    public static readonly VRJumpSetting Jumping = new();
    public static readonly VRRunSetting Running = new();
    public static readonly VRReachSetting GrabReach = new();
    public static readonly VRSwitchSetting Switching = new();
    public static readonly VREatSetting EatAtMouth = new();
    public static readonly VRHandSetting MainHand = new();
    public static readonly VRMoveSetting MoveDirection = new();
    public static readonly VRTurnSetting Turning = new();
    public static readonly VRSnapSetting SnapAngle = new();
    public static readonly VRTurnSpeedSetting TurnSpeed = new();
    public static readonly VRVignetteSetting Vignette = new();
    public static readonly VRHoldSetting Hold = new();
    public static readonly VRBodySetting ShowBody = new();
    public static readonly VRBodyBackSetting BodyBack = new();
    public static readonly VRHudPlaceSetting HudPlace = new();
    public static readonly VRHudSizeSetting HudSize = new();
    public static readonly VRHudDistanceSetting HudDistance = new();
    public static readonly VRVibrationSetting Vibration = new();
    public static readonly VRWorldScaleSetting WorldScale = new();
    public static readonly VRRenderScaleSetting RenderScale = new();

    /// <summary>In the order they appear on the tab.</summary>
    public static readonly Setting[] All =
    {
        StartInVR, Position, HeightAdjust, Climbing, Weight, Grip, SolidHands, Crouching, Jumping, Running, GrabReach, Hold, Switching, EatAtMouth, MainHand,
        MoveDirection, Turning, SnapAngle, TurnSpeed, Vignette, ShowBody, BodyBack, HudPlace, HudSize, HudDistance, Vibration, WorldScale, RenderScale
    };

    public static bool Seated => Position.Value == PlayPosition.Seated;
    public static bool WristHud => HudPlace.Value == PeakVR.HudPlace.Wrist;
    public static bool HoldAnywhere => Hold.Value == HoldPlace.Anywhere;
    public static bool HandClimbing => Climbing.Value == ClimbStyle.Hands;
    public static bool PhysicalCrouch => !Seated && Crouching.Value != MoveInput.Button;
    public static bool ButtonCrouch => Seated || Crouching.Value != MoveInput.Physical;
    public static bool PhysicalJump => !Seated && Jumping.Value != MoveInput.Button;
    public static bool ButtonJump => Seated || Jumping.Value != MoveInput.Physical;

    public static bool ArmsRun => Running.Value != MoveInput.Button;
    public static bool ButtonRun => Running.Value != MoveInput.Physical;
    public static bool StickSwitches => Switching.Value == SwitchStyle.BeltOrStick;

    /// <summary>Loads saved values before the game's own settings exist, because VR has to start earlier than they do.</summary>
    public static void LoadEarly()
    {
        var save = new CustomSettingsSaveLoad();
        foreach (Setting setting in All)
            setting.Load(save);
    }

    public static void Register(SettingsHandler handler)
    {
        foreach (Setting setting in All.Concat(VRControls.All))
            handler.AddSetting(setting);
    }

    private const string KeyPrefix = "PeakVR ";

    /// <summary>PEAK looks names up in its text table, which has its own entries for things like "Jump".</summary>
    public static string TextKey(string name) => KeyPrefix + name;

    /// <summary>Adds the names to PEAK's text table. Untranslated languages fall back to the first entry.</summary>
    public static void AddText(Dictionary<string, List<string>> table)
    {
        int languages = Enum.GetValues(typeof(LocalizedText.Language)).Length;
        foreach (string key in All.Concat(VRControls.All).Cast<IExposedSetting>().Select(s => s.GetDisplayName()))
        {
            var row = Enumerable.Repeat("", languages).ToList();
            row[0] = key.Substring(KeyPrefix.Length);
            table[key.ToUpperInvariant()] = row;
        }
    }
}

public abstract class VRSlider : FloatSetting, IExposedSetting
{
    private readonly string name;
    private readonly float defaultValue;
    private readonly float2 range;
    private readonly bool percent;

    protected VRSlider(string name, float defaultValue, float min, float max, bool percent = false)
    {
        this.name = name;
        this.defaultValue = defaultValue;
        this.percent = percent;
        range = new float2(min, max);
        Value = defaultValue;
    }

    public string GetDisplayName() => VRSettings.TextKey(name);
    public string GetCategory() => VRSettings.Category.ToString();
    public override float GetDefaultValue() => defaultValue;
    public override float2 GetMinMaxValue() => range;
    public override DisplayType GetDisplayType() => percent ? DisplayType.Percentage : DisplayType.Number;
    public override void ApplyValue() { }
}

public abstract class VRChoice<T> : EnumSetting<T>, IExposedSetting, ICustomLocalizedEnumSetting where T : unmanaged, Enum
{
    private readonly string name;
    private readonly T defaultValue;
    private readonly string[] labels;

    /// <param name="labels">What each choice is called on screen, in enum order.</param>
    protected VRChoice(string name, T defaultValue, params string[] labels)
    {
        this.name = name;
        this.defaultValue = defaultValue;
        this.labels = labels;
        Value = defaultValue;
    }

    public string GetDisplayName() => VRSettings.TextKey(name);
    public string GetCategory() => VRSettings.Category.ToString();
    public override T GetDefaultValue() => defaultValue;
    public override List<LocalizedString> GetLocalizedChoices() => null;
    public virtual List<string> GetCustomLocalizedChoices() => labels.ToList();
    public void RegisterCustomLocalized(Action action) => LocalizedText.OnLangugageChanged += action;
    public void DeregisterCustomLocalized(Action action) => LocalizedText.OnLangugageChanged -= action;
    public override void ApplyValue() { }
}

public abstract class VRToggle : VRChoice<OffOnMode>
{
    protected VRToggle(string name, bool on) : base(name, on ? OffOnMode.ON : OffOnMode.OFF) { }

    public bool On => Value == OffOnMode.ON;

    // PEAK already translates OFF and ON.
    public override List<string> GetCustomLocalizedChoices() => GetUnlocalizedChoices().Select(s => LocalizedText.GetText(s)).ToList();
}

public sealed class VRStartSetting : VRToggle { public VRStartSetting() : base("Start In VR (Needs Restart)", true) { } }
public sealed class VRPositionSetting : VRChoice<PlayPosition>
{
    public VRPositionSetting() : base("Play Position", PlayPosition.Standing, "STANDING", "SEATED") { }

    public override void ApplyValue() => PeakVR.Game.VRRig.OnPositionSettingChanged();
}
public sealed class VRHeightSetting : VRSlider { public VRHeightSetting() : base("Height Adjustment (Meters)", 0f, -0.5f, 0.5f) { } }
public sealed class VRClimbSetting : VRChoice<ClimbStyle> { public VRClimbSetting() : base("Climbing", ClimbStyle.Hands, "HAND OVER HAND", "THUMBSTICK") { } }
public sealed class VRWeightSetting : VRSlider { public VRWeightSetting() : base("Body Weight While Climbing", 1f, 0f, 1f, true) { } }
public sealed class VRSolidSetting : VRToggle { public VRSolidSetting() : base("Hands Stop At Walls", true) { } }
public sealed class VRGripSetting : VRChoice<GripStyle> { public VRGripSetting() : base("Grip", GripStyle.Hold, "HOLD", "TOGGLE") { } }
public sealed class VRCrouchSetting : VRChoice<MoveInput> { public VRCrouchSetting() : base("Crouching", MoveInput.Both, "BODY OR BUTTON", "BODY", "BUTTON") { } }
public sealed class VRJumpSetting : VRChoice<MoveInput> { public VRJumpSetting() : base("Jumping", MoveInput.Both, "BODY OR BUTTON", "BODY", "BUTTON") { } }
public sealed class VRRunSetting : VRChoice<MoveInput> { public VRRunSetting() : base("Running", MoveInput.Both, "SWING ARMS OR BUTTON", "SWING ARMS", "BUTTON") { } }
public sealed class VRReachSetting : VRChoice<GrabReach> { public VRReachSetting() : base("Pick Things Up", PeakVR.GrabReach.Far, "FROM A STEP AWAY", "ONLY BY TOUCHING") { } }
public sealed class VRSwitchSetting : VRChoice<SwitchStyle> { public VRSwitchSetting() : base("Switch Items With", SwitchStyle.Belt, "TOOL BELT", "TOOL BELT OR STICK") { } }
public sealed class VREatSetting : VRToggle { public VREatSetting() : base("Eat By Raising Food To Mouth", true) { } }
public sealed class VRHandSetting : VRChoice<HandChoice> { public VRHandSetting() : base("Main Hand", HandChoice.Right, "RIGHT", "LEFT") { } }
public sealed class VRMoveSetting : VRChoice<MoveDirection> { public VRMoveSetting() : base("Move Towards", PeakVR.MoveDirection.Head, "WHERE I LOOK", "WHERE I POINT") { } }
public sealed class VRTurnSetting : VRChoice<TurnStyle> { public VRTurnSetting() : base("Turning", TurnStyle.Snap, "SNAP", "SMOOTH", "OFF") { } }
public sealed class VRSnapSetting : VRSlider { public VRSnapSetting() : base("Snap Turn Angle", 45f, 15f, 90f) { } }
public sealed class VRTurnSpeedSetting : VRSlider { public VRTurnSpeedSetting() : base("Smooth Turn Speed", 120f, 45f, 270f) { } }
public sealed class VRVignetteSetting : VRSlider { public VRVignetteSetting() : base("Comfort Vignette", 0.5f, 0f, 1f, true) { } }
public sealed class VRHoldSetting : VRChoice<HoldPlace> { public VRHoldSetting() : base("Hold Items", HoldPlace.Anywhere, "WHERE I GRAB THEM", "BY THE HANDLE") { } }
public sealed class VRBodySetting : VRToggle { public VRBodySetting() : base("See My Own Body", true) { } }
public sealed class VRBodyBackSetting : VRSlider { public VRBodyBackSetting() : base("Move Body Back (Meters)", 0.22f, 0f, 0.5f) { } }
public sealed class VRHudPlaceSetting : VRChoice<HudPlace> { public VRHudPlaceSetting() : base("Stamina Bar", PeakVR.HudPlace.Wrist, "ON MY WRIST", "FLOATING") { } }
public sealed class VRHudSizeSetting : VRSlider { public VRHudSizeSetting() : base("HUD Size", 1f, 0.5f, 1.5f, true) { } }
public sealed class VRHudDistanceSetting : VRSlider { public VRHudDistanceSetting() : base("HUD Distance (Meters)", 2f, 1f, 5f) { } }
public sealed class VRVibrationSetting : VRSlider { public VRVibrationSetting() : base("Vibration", 1f, 0f, 1f, true) { } }
public sealed class VRWorldScaleSetting : VRSlider { public VRWorldScaleSetting() : base("Player Size", 1f, 0.5f, 1.5f, true) { } }
public sealed class VRRenderScaleSetting : VRSlider { public VRRenderScaleSetting() : base("VR Render Scale", 1f, 0.5f, 1.5f, true) { } }
