using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ProbablyStolenMods
{
    internal static class GameSettings
    {
        internal static void Toggle(string mod, ConfigEntry<bool> entry) =>
            ModHelper.AddGameOptionToggle(mod, "controls", entry.Key, entry.Label, () => entry.Value, entry.Set, entry.Tooltip);

        // The native key recorder rejects collisions even for a chord or a deliberate Alt override.
        // Offer physical keys directly, with common choices first.
        internal static void Key(string mod, ConfigEntry<string> entry)
        {
            var keys = new[] { KeyCode.None, KeyCode.LeftAlt, KeyCode.RightAlt, KeyCode.LeftControl, KeyCode.RightControl,
                KeyCode.LeftShift, KeyCode.RightShift, KeyCode.Tab, KeyCode.BackQuote, KeyCode.F6, KeyCode.F9 }
                .Concat(Enum.GetValues(typeof(KeyCode)).Cast<KeyCode>().Where(k =>
                    k > KeyCode.None && k <= KeyCode.Mouse6 && k != KeyCode.Mouse0 && k != KeyCode.Escape)).Distinct().ToList();
            var names = keys.Select(KeyBindHelper.KeyName).ToList();
            ModHelper.AddGameOptionDropdown(mod, "controls", entry.Key, entry.Label, () => names,
                () => Enum.TryParse(entry.Value, true, out KeyCode key) ? Math.Max(0, keys.IndexOf(key)) : 0,
                i => entry.Set(keys[i].ToString()));
        }
    }
}
