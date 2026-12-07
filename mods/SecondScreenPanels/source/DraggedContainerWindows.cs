using System.Collections.Generic;
using HarmonyLib;

namespace SecondScreen
{
    internal static class DraggedContainerWindows
    {
        private static GameItemElement single;
        private static readonly List<GameItemElement> group = new List<GameItemElement>();
        internal static GameItem Reopening { get; private set; }

        internal static void Clear() { single = null; group.Clear(); }

        internal static bool TemporarilyClosed(int id) =>
            (single?.uniqueId == id && !IsOpen(single)) ||
            group.Exists(item => item?.uniqueId == id && !IsOpen(item));

        private static bool IsOpen(GameItemElement item) =>
            item?.contentWindow?.handler != null && item.contentWindow.IsVisible();

        private static void Restore(GameItemElement item)
        {
            if (item == null || item.IsDestroyed() || item.parentInventory == null ||
                item.contentWindow?.handler == null || item.contentWindow.isLocked || item.contentWindow.IsVisible()) return;
            var previous = Reopening;
            Reopening = item;
            try { ItemMouseDoubleClickHandler.current?.OpenContentAction(item, Desktop.MousePosition()); }
            finally { Reopening = previous; }
        }

        [HarmonyPatch(typeof(ItemMouseDragHandler), "StartDrag")]
        private static class SingleStart
        {
            private static void Prefix(GameItemElement ___currentItem)
            {
                if (Desktop.Active && IsOpen(___currentItem))
                {
                    ModHelper.Lookup<System.Action>(ViewDisplayServices.ViewsId, "before-container-drag")?.Invoke();
                    single = ___currentItem;
                }
            }
        }

        [HarmonyPatch]
        private static class SingleEnd
        {
            private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(ItemMouseDragHandler), "EndDrag");
                // The game can hide the window and then reject a pickup. Release still resets the handler.
                yield return AccessTools.Method(typeof(ItemMouseDragHandler), "OnEventReset");
            }

            private static void Postfix()
            {
                var item = single;
                single = null;
                Restore(item);
            }
        }

        [HarmonyPatch(typeof(ItemMultiSelectHandler), "StartGroupDrag")]
        private static class GroupStart
        {
            private static void Prefix(List<GameItemElement> ___selectedItems)
            {
                group.Clear();
                if (!Desktop.Active) return;
                foreach (var item in ___selectedItems)
                    if (IsOpen(item)) group.Add(item);
                if (group.Count != 0) ModHelper.Lookup<System.Action>(ViewDisplayServices.ViewsId, "before-container-drag")?.Invoke();
            }
        }

        [HarmonyPatch]
        private static class GroupEnd
        {
            private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(ItemMultiSelectHandler), "EndGroupDrag");
                yield return AccessTools.Method(typeof(ItemMultiSelectHandler), "OnEventReset");
            }

            private static void Postfix()
            {
                foreach (var item in group) Restore(item);
                group.Clear();
            }
        }
    }
}
