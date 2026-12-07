using HarmonyLib;

namespace WindowViews
{
    [HarmonyPatch(typeof(GameItem), nameof(GameItem.RestoreContentWindowPosition))]
    internal static class ViewContentPosition
    {
        private static bool Prefix(GameItem __instance)
        {
            if (!PanelViews.UsesViewPosition(__instance)) return true;
            var place = PanelViews.Position(__instance);
            if (place != null)
            {
                __instance.contentWindow.rectTransform.anchoredPosition = place.position;
                __instance.contentWindow.FixBounds();
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(GameItem), nameof(GameItem.RememberContentWindowPositionIfMine))]
    internal static class RememberViewPosition
    {
        private static bool Prefix() => !PanelViews.MovingPreview;
        private static void Postfix(GameItem __instance, PixelWindow window) => PanelViews.Remember(__instance, window);
    }

    [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.SaveGame))]
    internal static class Saving
    {
        [HarmonyBefore("mod.ch4acko3_second_screen_prototype")]
        private static void Prefix() => PanelViews.SaveCurrent();
    }

    [HarmonyPatch(typeof(EmporiumEntry), nameof(EmporiumEntry.OnLeaveStore))]
    internal static class LeaveStore
    {
        [HarmonyBefore("mod.ch4acko3_second_screen_prototype")]
        private static void Prefix() => PanelViews.SaveCurrent();
    }
}
