using System.Collections.Generic;
using UnityEngine;

namespace SecondScreen
{
    internal static class DisplayChoice
    {
        private static readonly List<DisplayInfo> layout = new List<DisplayInfo>();
        private static readonly List<string> keys = new List<string> { "Auto" };
        private static string Text(string key) => ModHelper.GetLocalized(ContentScreen.ModId, key);

        // Unity can enumerate secondary outputs and desktop monitors in different orders.
        private static int LayoutIndex(int outputIndex)
        {
            var output = Display.displays[outputIndex];
            int ordinal = 0;
            for (int j = 1; j < outputIndex; j++)
            {
                var prior = Display.displays[j];
                if (prior.systemWidth == output.systemWidth && prior.systemHeight == output.systemHeight) ordinal++;
            }
            for (int j = 1; j < layout.Count; j++)
            {
                var info = layout[j];
                if (info.width != output.systemWidth || info.height != output.systemHeight || info.Equals(layout[0])) continue;
                if (ordinal-- == 0) return j;
            }
            return -1;
        }

        // Unity exposes monitor names but no persistent hardware ID. Distinguish identical names by occurrence.
        private static string Identity(int i)
        {
            int ordinal = 1;
            for (int j = 1; j < i; j++)
                if (layout[j].name == layout[i].name) ordinal++;
            return $"{layout[i].name} #{ordinal}";
        }

        // The main-menu text field also accepts the number shown in the in-game dropdown.
        private static string OutputKey(int outputIndex, int match) =>
            ScreenShortcut.Output == (outputIndex + 1).ToString() ? ScreenShortcut.Output : Identity(match);

        internal static int Resolve()
        {
            Screen.GetDisplayLayout(layout);
            if (layout.Count < 2 || !Screen.mainWindowDisplayInfo.Equals(layout[0])) return -1;
            int fallback = -1;
            for (int i = 1; i < Display.displays.Length; i++)
            {
                int match = LayoutIndex(i);
                if (match < 1) continue;
                if (fallback < 0) fallback = i;
                if (ScreenShortcut.Output == "Auto" || OutputKey(i, match) == ScreenShortcut.Output) return i;
            }
            return fallback;
        }

        internal static IList<string> Labels()
        {
            Screen.GetDisplayLayout(layout);
            keys.Clear();
            keys.Add("Auto");
            var labels = new List<string> { Text("display_auto") };
            for (int i = 1; i < Display.displays.Length; i++)
            {
                int match = LayoutIndex(i);
                if (match < 1) continue;
                var info = layout[match];
                keys.Add(OutputKey(i, match));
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
