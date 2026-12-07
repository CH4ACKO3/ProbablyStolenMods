using ProbablyStolenMods;
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Newtonsoft.Json;
using UnityEngine;

namespace WindowViews
{
    internal static class PanelViews
    {
        internal sealed class Panel
        {
            public int item;
            public bool examine, secondary;
            public float x, y, left, bottom, width, height;
        }

        internal sealed class View
        {
            public string name;
            public int number;
            public Dictionary<int, Placement> positions = new Dictionary<int, Placement>();
            public List<Panel> panels = new List<Panel>();
        }

        internal sealed class Placement
        {
            public bool secondary;
            public float x, y;
            [JsonIgnore] public Vector2 position { get => new Vector2(x, y); set { x = value.x; y = value.y; } }
        }

        private sealed class Saved
        {
            public int current;
            public bool independentPositions;
            public List<View> views = new List<View>();
        }

        private const string Key = "panel-views-v1";
        private static Saved state;
        private static PlayerStore owner;
        private static bool restore, applying;

        internal static bool UsesViewPosition(GameItem item) =>
            state != null && owner == PlayerStore.Instance && (state.views.Count > 1 || state.independentPositions) &&
            ShopInput.InStoreView() && item != null && Owner(item.contentWindow) == item;

        internal static Placement Position(GameItem item) =>
            state.views[Current].positions.TryGetValue(item.GetUniqueID(), out var place) ? place : null;

        internal static void Remember(GameItem item, PixelWindow window)
        {
            if (applying || preview >= 0 || state == null || owner != PlayerStore.Instance ||
                window != item.contentWindow || Owner(window) != item || !window.IsVisible() || !ShopInput.InStoreView()) return;
            var positions = state.views[Current].positions;
            int id = item.GetUniqueID();
            if (!DisplayLink.Active && positions.TryGetValue(id, out var old) && old.secondary) return;
            positions[id] = new Placement { secondary = DisplayLink.Contains(window), position = window.rectTransform.anchoredPosition };
        }
        private static int preview = -1;
        internal static bool MovingPreview { get; private set; }
        internal static int Current => state.current;
        internal static IReadOnlyList<View> Views => state.views;

        internal static void Reset() { owner = null; state = null; restore = false; preview = -1; }
        internal static void Loaded() { Reset(); restore = true; }

        internal static void RestoreLoaded()
        {
            if (!restore || !ShopInput.InStoreView() || WindowsHandler.current == null) return;
            restore = false;
            Read();
            if (state != null) Apply(state.views[Current]);
        }

        private static void Read()
        {
            owner = PlayerStore.Instance;
            string data = ModHelper.GetModData(Mod.Id, Key) ?? ModHelper.GetModData(DisplayLink.ScreenId, Key);
            if (string.IsNullOrEmpty(data)) return;
            try
            {
                var saved = JsonConvert.DeserializeObject<Saved>(data);
                if (saved?.views == null || saved.current < 0 || saved.current >= saved.views.Count ||
                    saved.views.Any(v => v?.panels == null || v.panels.Any(p => p == null))) return;
                for (int i = 0; i < saved.views.Count; i++)
                {
                    var view = saved.views[i];
                    if (view.number <= 0) view.number = i + 1;
                    view.positions ??= new Dictionary<int, Placement>();
                }
                state = saved;
            }
            catch (JsonException e) { Debug.LogWarning("[SecondScreen] Could not read panel views: " + e.Message); }
        }

        internal static void Open()
        {
            RestoreLoaded();
            if (owner != PlayerStore.Instance) { Reset(); Read(); }
            if (state == null) state = new Saved { views = { new View { number = 1 } } };
            Capture();
        }

        internal static void BeforeContainerDrag()
        {
            if (state != null && owner == PlayerStore.Instance && preview < 0 && ShopInput.InStoreView()) Capture();
        }

        private static void Write() =>
            ModHelper.SetModData(Mod.Id, Key, JsonConvert.SerializeObject(state));

        internal static void SaveCurrent()
        {
            EndPreview();
            if (state == null || owner != PlayerStore.Instance || restore || !ShopInput.InStoreView() || WindowsHandler.current == null) return;
            Capture();
            Write();
        }

        private static GameItem Owner(PixelWindow w) =>
            w?.handler != null && w.canMove && !w.isLocked && !DisplayLink.Registered(w.rectTransform)
                ? w.parentItems.Find(i => i != null && GeneralHelper.IsItemOwned(i) && (i.contentWindow == w || i.examineWindow == w))
                : null;

        internal static bool Owned(PixelWindow window) => Owner(window) != null;

        private static void Capture()
        {
            var view = state.views[Current];
            var panels = new List<Panel>();
            var corners = new Vector3[4];
            foreach (var w in WindowsHandler.current.visibleWindows)
            {
                var item = Owner(w);
                if (item == null || !w.IsVisible()) continue;
                var rect = w.rectTransform;
                int id = item.GetUniqueID();
                bool examine = item.contentWindow != w;
                var old = view.panels.Find(p => p.item == id && p.examine == examine);
                // A save opened on one screen keeps its second-screen placement.
                if (!DisplayLink.Active && old?.secondary == true) { panels.Add(old); continue; }
                var canvas = rect.GetComponentInParent<Canvas>().rootCanvas.pixelRect;
                rect.GetWorldCorners(corners);
                panels.Add(new Panel { item = id, examine = examine, secondary = DisplayLink.Contains(w),
                    x = rect.anchoredPosition.x, y = rect.anchoredPosition.y,
                    left = (corners[0].x - canvas.x) / canvas.width, bottom = (corners[0].y - canvas.y) / canvas.height,
                    width = (corners[2].x - corners[0].x) / canvas.width, height = (corners[2].y - corners[0].y) / canvas.height });
            }
            foreach (var hidden in view.panels)
                if (!hidden.examine && DisplayLink.TemporarilyClosed(hidden.item))
                    panels.Add(hidden);
            view.panels = panels;
        }

        private static void AppendEmpty() =>
            state.views.Add(new View { number = state.views.Max(v => v.number) + 1 });

        internal static void AddEmpty()
        {
            EndPreview();
            Capture();
            AppendEmpty();
            Write();
        }

        internal static void Select(int index)
        {
            if (state == null || owner != PlayerStore.Instance || index < 0 || index > state.views.Count || !ShopInput.InStoreView()) return;
            if (preview < 0) Capture();
            int shown = preview < 0 ? Current : preview;
            preview = -1;
            if (index == state.views.Count) AppendEmpty();
            var carried = ViewDrag.Carried;
            if (carried != null && index != Current)
            {
                var item = Owner(carried);
                Remember(item, carried);
                state.views[Current].panels.RemoveAll(p => p.item == item.uniqueId && p.examine == (carried != item.contentWindow));
            }
            if (index != Current) DisplayLink.ClearDragged();
            if (index != shown) Apply(state.views[index]);
            state.current = index;
            if (carried != null) Capture();
            Write();
        }

        internal static string Name(int index) => string.IsNullOrWhiteSpace(state.views[index].name)
            ? ModHelper.GetLocalized(Mod.Id, "view_number", state.views[index].number) : state.views[index].name;

        internal static void Remove(int index)
        {
            if (!ValidView(index)) return;
            EndPreview();
            Capture();
            var active = state.views[Current];
            state.views.RemoveAt(index);
            state.independentPositions = true;
            if (state.views.Count == 0) state.views.Add(new View { number = 1 });
            state.current = state.views.IndexOf(active);
            if (Current < 0)
            {
                state.current = Math.Min(index, state.views.Count - 1);
                Apply(state.views[Current]);
            }
            Write();
        }

        internal static void Move(int from, int to)
        {
            if (from == to || !ValidView(from) || !ValidView(to)) return;
            EndPreview();
            Capture();
            var active = state.views[Current];
            var moved = state.views[from];
            state.views.RemoveAt(from);
            state.views.Insert(to, moved);
            state.current = state.views.IndexOf(active);
            Write();
        }

        private static bool ValidView(int index) => state != null && owner == PlayerStore.Instance &&
            ShopInput.InStoreView() && index >= 0 && index < state.views.Count;

        internal static void Rename(int index, string name)
        {
            if (owner != PlayerStore.Instance || state == null || index < 0 || index >= state.views.Count) return;
            state.views[index].name = name?.Trim();
            Write();
        }

        internal static void Preview(int index)
        {
            if (state == null || owner != PlayerStore.Instance || index == preview) return;
            if (index == Current || index < 0 || index > state.views.Count) { EndPreview(); return; }
            if (preview < 0) Capture();
            preview = index;
            ShowPreview(index == state.views.Count ? new View() : state.views[index]);
        }

        internal static void EndPreview()
        {
            if (preview < 0) return;
            preview = -1;
            if (state != null && owner == PlayerStore.Instance && WindowsHandler.current != null && EmporiumEntry.Instance != null)
                ShowPreview(state.views[Current]);
        }

        private static void ShowPreview(View view)
        {
            MovingPreview = true;
            try { Apply(view); }
            finally { MovingPreview = false; }
        }

        // Reopening an inventory refreshes its contents. The native drop handler refreshes held
        // items on release; refreshing them here would reset the live drag sprite and stack count.
        [HarmonyPatch(typeof(GameItemElement), nameof(GameItemElement.ValidateSelect))]
        private static class KeepDraggedItem
        {
            private static bool Prefix(GameItemElement __instance)
            {
                if (!applying) return true;
                var drag = ItemMouseDragHandler.current;
                if (drag?.IsDraggingItem == true && drag.GetCurrentItem() == __instance) return false;
                return ItemMultiSelectHandler.current?.IsGroupDraggingItem(__instance) != true;
            }
        }

        private static void Apply(View view)
        {
            applying = true;
            try { ApplyWindows(view); }
            finally { applying = false; }
        }

        internal static Dictionary<int, GameItem> ItemsById()
        {
            var store = EmporiumEntry.Instance;
            var items = store.GetAllItems();
            GraphUtils.CollectAllChildrenType(store.hirelingInv, items);
            GraphUtils.CollectAllChildrenType(store.cassettePlayerElement, items);
            var byId = new Dictionary<int, GameItem>();
            foreach (var i in items) if (i.uniqueId != 0) byId[i.uniqueId] = i;
            return byId;
        }

        private static void ApplyWindows(View view)
        {
            var byId = ItemsById();
            var targets = new List<(Panel place, PixelWindow window)>();
            foreach (var p in view.panels)
                if (byId.TryGetValue(p.item, out var item))
                {
                    var w = p.examine ? item.examineWindow : item.contentWindow;
                    if (Owner(w) == item) targets.Add((p, w));
                }
            var carried = ViewDrag.Carried;
            var keep = new HashSet<PixelWindow>(targets.Select(t => t.window));
            if (carried != null) keep.Add(carried);
            foreach (var w in WindowsHandler.current.visibleWindows.ToArray())
                if (Owner(w) != null && !keep.Contains(w)) w.Hide();
            foreach (var (p, w) in targets)
            {
                if (w == carried) continue;
                if (!w.IsVisible())
                {
                    w.SetTitle(byId[p.item].GetDisplayName(preferCustomName: true));
                    w.Show();
                }
                if (DisplayLink.Active) DisplayLink.SetNativeDisplay(w, p.secondary);
                w.ToFront();
                w.rectTransform.anchoredPosition = new Vector2(p.x, p.y);
                w.FixBounds();
            }
            carried?.ToFront();
        }
    }
}
