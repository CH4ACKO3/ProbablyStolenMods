using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ProbablyStolenMods
{
    internal static class ShopInput
    {
        internal static bool InStoreView()
        {
            var store = EmporiumEntry.Instance;
            var map = MapUIManager.Instance;
            return store != null && store.storePhysical != null && store.storePhysical.activeInHierarchy &&
                PlayerStore.Instance != null && PlayerStore.Instance.playerLocation == PlayerStore.PlayerLocation.IN_STORE &&
                (map == null || (!map.IsOutside && !map.IsInTransit)) && !TransitUI.IsOpen &&
                !RunSummaryUI.IsOpen && !(GameOverUIManager.Instance?.uiPanel?.activeInHierarchy ?? false);
        }

        internal static bool Busy() => Input.GetMouseButton(0) || UIDragHandler.isDraggingAnyUI ||
            (ItemMouseDragHandler.current != null && ItemMouseDragHandler.current.IsDraggingItem) ||
            (ItemMultiSelectHandler.current != null && ItemMultiSelectHandler.current.IsGroupDragging);

    }
    internal static class InputGuard
    {
        private static readonly FieldInfo Block = AccessTools.Field(typeof(OverlayHandler), "mouseBlockStacks");
        private static readonly FieldInfo Fade = AccessTools.Field(typeof(OverlayHandler), "isFadeBlock");
        private static readonly FieldInfo Confirm = AccessTools.Field(typeof(OverlayHandler), "confirmWindow");
        internal static bool SecondaryBlocked()
        {
            var overlay = OverlayHandler.current;
            var ui = StoreUIManager.Instance;
            return KeyBindHelper.SuppressHotkeys || StoreUIManager.IsAnyTyping() ||
                (RenderHandler.current != null && !RenderHandler.current.windowUICanvas.gameObject.activeInHierarchy) ||
                (ui?.blackscreen?.gameObject.activeInHierarchy ?? false) ||
                (ui?.escapeUIManager?.menuPanel?.activeInHierarchy ?? false) || (ui?.gameOptionUIManager?.IsOpen ?? false) ||
                (EndOfDayUIManager.Instance?.IsOpen ?? false) || WildNetworkUI.IsOpen ||
                (overlay != null && ((int)Block.GetValue(overlay) > 0 || (bool)Fade.GetValue(overlay) ||
                    ((PixelWindow)Confirm.GetValue(overlay))?.IsVisible() == true || overlay.itemChooseWindow?.IsVisible() == true));
        }
    }

}
