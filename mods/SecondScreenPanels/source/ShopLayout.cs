using System.Collections.Generic;
using HarmonyLib;
using Newtonsoft.Json;
using UnityEngine;

namespace SecondScreen
{
    internal static class ShopLayout
    {
        private const string Key = "open-secondary-windows";
        private static PlayerStore pending;
        private static readonly Dictionary<(string, string), Extension> extensions = new Dictionary<(string, string), Extension>();

        private sealed class Layout
        {
            public List<Entry> windows = new List<Entry>();
            public List<Extension> extensions = new List<Extension>();
        }

        internal class Placement
        {
            public float x, y;
            [JsonIgnore]
            public Vector2 position
            {
                get => new Vector2(x, y);
                set { x = value.x; y = value.y; }
            }
        }

        internal sealed class Extension : Placement
        {
            public string layer, id;
            public bool moved;
        }

        private sealed class Entry : Placement
        {
            public int item;
            public bool examine;
        }

        [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.SaveGame))]
        private static class Saving
        {
            // Assign any new item IDs before the game encodes inventory.
            private static void Prefix() => Capture();
        }

        internal static void Capture()
        {
            ModHelper.Lookup<System.Action>(ViewDisplayServices.ViewsId, "end-preview")?.Invoke();
            if (!Desktop.Active || PlayerStore.Instance == null || pending == PlayerStore.Instance) return;
            var layout = new Layout();
            var root = Desktop.WindowRoot.transform;
            // Unity sibling order is back to front, which is also the restore order.
            for (int i = 0; i < root.childCount; i++)
            {
                var window = root.GetChild(i).GetComponent<TreeNodeRender>()?.window;
                if (window?.handler == null || !window.IsVisible() || SecondScreenApi.Registered(window.rectTransform)) continue;
                foreach (var owner in window.parentItems)
                {
                    if (owner.contentWindow != window && owner.examineWindow != window) continue;
                    layout.windows.Add(new Entry { item = owner.GetUniqueID(), examine = owner.contentWindow != window,
                        position = window.rectTransform.anchoredPosition });
                    break;
                }
            }
            SecondScreenApi.CaptureLayout(layout.extensions);
            if (layout.windows.Count == 0 && layout.extensions.Count == 0) ModHelper.RemoveModData(ContentScreen.ModId, Key);
            else ModHelper.SetModData(ContentScreen.ModId, Key, JsonConvert.SerializeObject(layout));
        }

        internal static void Loaded()
        {
            extensions.Clear();
            pending = PlayerStore.Instance;
        }

        internal static void Reset()
        {
            extensions.Clear();
            pending = null;
        }

        internal static bool Take(CustomUIWindow window, out Extension entry) =>
            extensions.Remove((window.layerId, window.id), out entry);

        internal static void Restore()
        {
            if (pending == null || pending != PlayerStore.Instance || !Desktop.Active) return;
            pending = null;
            var data = ModHelper.GetModData(ContentScreen.ModId, Key);
            if (string.IsNullOrEmpty(data)) return;
            Layout layout;
            try { layout = JsonConvert.DeserializeObject<Layout>(data); }
            catch (JsonException) { return; }
            if (layout?.windows == null) return;
            if (layout.extensions != null)
                foreach (var extension in layout.extensions)
                    if (extension != null && !string.IsNullOrEmpty(extension.id))
                        extensions[(extension.layer, extension.id)] = extension;
            var items = new Dictionary<int, GameItem>();
            var store = EmporiumEntry.Instance;
            var savedItems = store.GetAllItems();
            GraphUtils.CollectAllChildrenType(store.hirelingInv, savedItems);
            GraphUtils.CollectAllChildrenType(store.cassettePlayerElement, savedItems);
            foreach (var item in savedItems)
                if (item != null && item.uniqueId != 0) items[item.uniqueId] = item;
            foreach (var entry in layout.windows)
            {
                if (entry == null || !items.TryGetValue(entry.item, out var item)) continue;
                var window = entry.examine ? item.examineWindow : item.contentWindow;
                if (window?.handler == null || window.isLocked || SecondScreenApi.Registered(window.rectTransform)) continue;
                Desktop.SetNativeDisplay(window, true);
                if (!window.IsVisible())
                {
                    window.SetTitle(item.GetDisplayName(preferCustomName: true));
                    window.Show();
                }
                window.rectTransform.anchoredPosition = entry.position;
                window.FixBounds();
                window.ToFront();
            }
        }
    }
}
