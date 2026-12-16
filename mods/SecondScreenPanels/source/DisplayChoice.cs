using System.Collections.Generic;
using UnityEngine;

namespace SecondScreen
{
    internal static class DisplayChoice
    {
        private static readonly List<DisplayInfo> layout = new List<DisplayInfo>();
        private static readonly List<string> keys = new List<string> { "Auto" };
        private static string Text(string key) => ModHelper.GetLocalized(ContentScreen.ModId, key);

        private static bool Matches(int i)
        {
            var output = Display.displays[i];
            return !layout[0].Equals(layout[i]) && layout[i].width == output.systemWidth &&
                layout[i].height == output.systemHeight;
        }

        // Unity exposes monitor names but no persistent hardware ID. Distinguish identical names by occurrence.
        private static string Identity(int i)
        {
            int ordinal = 1;
            for (int j = 1; j < i; j++)
                if (layout[j].name == layout[i].name) ordinal++;
            return $"{layout[i].name} #{ordinal}";
        }

        internal static int Resolve()
        {
            Screen.GetDisplayLayout(layout);
            if (layout.Count < 2 || !Screen.mainWindowDisplayInfo.Equals(layout[0])) return -1;
            int fallback = -1;
            for (int i = 1; i < layout.Count && i < Display.displays.Length; i++)
            {
                if (!Matches(i)) continue;
                if (fallback < 0) fallback = i;
                if (ScreenShortcut.Output == "Auto" || Identity(i) == ScreenShortcut.Output) return i;
            }
            return fallback;
        }

        internal static IList<string> Labels()
        {
            Screen.GetDisplayLayout(layout);
            keys.Clear();
            keys.Add("Auto");
            var labels = new List<string> { Text("display_auto") };
            for (int i = 1; i < layout.Count && i < Display.displays.Length; i++)
            {
                if (!Matches(i)) continue;
                var info = layout[i];
                keys.Add(Identity(i));
                string side = Desktop.Side(i);
                labels.Add($"{i + 1} · {info.name} {info.width}×{info.height}" +
                    (side == null ? "" : $" ({Text(side)})"));
            }
            if (!keys.Contains(ScreenShortcut.Output))
            {
                keys.Add(ScreenShortcut.Output);
                labels.Add(Text("display_offline"));
            }
            return labels;
        }

        internal static int Selected()
        {
            if (keys.Count == 1 && ScreenShortcut.Output != "Auto") Labels();
            return Mathf.Max(0, keys.IndexOf(ScreenShortcut.Output));
        }
        internal static string Key(int index) => keys[index];
    }
}
