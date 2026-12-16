using System;
using ProbablyStolenMods;
using UnityEngine;

namespace SecondScreen
{
    internal static class ScreenShortcut
    {
        private static readonly string[] Chords = { "None", "Ctrl", "Shift", "Ctrl+Shift", "Alt", "Ctrl+Alt", "Shift+Alt", "Ctrl+Shift+Alt" };
        private static ConfigEntry<string> mainKey, modifiers, output;
        internal static string Output => output.Value;
        private static ConfigEntry<int> scalePercent;
        private const int MinScalePercent = 25, MaxScalePercent = 400;
        private static KeyCode key;
        private static int mask;

        internal static float PanelScale => scalePercent.Value / 100f;

        internal static void Init()
        {
            var config = ModConfig.For(ContentScreen.ModId);
            mainKey = config.Define("toggle_key", "F9", "Controls", () => "副屏开关主键");
            modifiers = config.Define("toggle_modifiers", "Ctrl+Shift", "Controls", () => "副屏开关组合键", choices: Chords);
            output = config.Define("panel_display", "Auto", "Display",
                () => ModHelper.GetLocalized(ContentScreen.ModId, "panel_display"));
            scalePercent = config.Define("panel_scale_percent", 100, "Display",
                () => ModHelper.GetLocalized(ContentScreen.ModId, "panel_scale"),
                min: MinScalePercent, max: MaxScalePercent);
            mainKey.OnChanged += _ => Read();
            modifiers.OnChanged += _ => Read();
            Read();
        }

        private static void Read()
        {
            if (!Enum.TryParse(mainKey.Value, true, out key) || !Enum.IsDefined(typeof(KeyCode), key)) key = KeyCode.None;
            mask = Array.IndexOf(Chords, modifiers.Value);
        }

        internal static void AddOptions()
        {
            ModHelper.AddGameOptionSection(ContentScreen.ModId, "controls",
                () => ModHelper.GetLocalized(ContentScreen.ModId, "options_section"));
            GameSettings.Key(ContentScreen.ModId, mainKey);
            ModHelper.AddGameOptionDropdown(ContentScreen.ModId, "controls", modifiers.Key, modifiers.Label,
                () => Chords, () => Math.Max(0, mask), i => modifiers.Set(Chords[i]));
            ModHelper.AddGameOptionDropdown(ContentScreen.ModId, "controls", output.Key, output.Label,
                DisplayChoice.Labels, DisplayChoice.Selected, i => output.Set(DisplayChoice.Key(i)),
                () => ModHelper.GetLocalized(ContentScreen.ModId, "display_hint"));
            ModHelper.AddGameOptionSlider(ContentScreen.ModId, "controls", scalePercent.Key, scalePercent.Label,
                () => scalePercent.Value, value => scalePercent.Set(Mathf.RoundToInt(value)),
                MinScalePercent, MaxScalePercent, wholeNumbers: true, valueText: value => $"{value:0}%");
        }

        internal static bool Pressed(bool ctrl, bool shift)
        {
            if (key == KeyCode.None || !Input.GetKeyDown(key)) return false;
            bool alt = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
            int held = (ctrl ? 1 : 0) | (shift ? 2 : 0) | (alt ? 4 : 0);
            if (key == KeyCode.LeftControl || key == KeyCode.RightControl) held &= ~1;
            if (key == KeyCode.LeftShift || key == KeyCode.RightShift) held &= ~2;
            if (key == KeyCode.LeftAlt || key == KeyCode.RightAlt) held &= ~4;
            return held == mask;
        }
    }
}
