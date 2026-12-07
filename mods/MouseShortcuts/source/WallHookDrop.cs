using HarmonyLib;

namespace RightClickClose
{
    [HarmonyPatch(typeof(GameItem))]
    internal static class WallHookDrop
    {
        private static SlotMarker FindBackpackSlot(GameItem hook, GameItem item)
        {
            if (!Mod.Enabled || !(hook.contentWindow?.child is MachineryPanelRow row) || !hook.IsTag("DOREMI_WALLHOOK") ||
                item == null || item == hook || item.IsTag("DOREMI_WALLHOOK") ||
                !(ItemMouseDragHandler.current?.IsDraggingItem == true && ItemMouseDragHandler.current.GetCurrentItem() == item ||
                  ItemMultiSelectHandler.current?.IsGroupDraggingItem(item) == true) ||
                !GeneralHelper.IsItemEffectivelyOwned(item) || !GeneralHelper.IsItemEffectivelyOwned(hook) ||
                GeneralHelper.IsDisplayOnly(item) || GeneralHelper.IsDisplayOnly(hook) || !item.MayRemove() ||
                GraphUtils.FindParentEquals(hook, item) || GraphUtils.FindParentEquals(item, hook)) return null;

            var content = row.GetPanel("backpacks")?.content;
            if (content is MachineryIntake intake) content = intake.content;
            if (!(content is GridPixelElement grid)) return null;

            for (int x = 0; x < grid.gridWidth; x++)
            {
                if (!(grid.GetElement(x, 0) is GameSlotInventory hanger)) continue;
                // Wall Hook owns the backpack whitelist, including when all its hangers are occupied.
                if (hanger.MayHaveValidInventorySlot(item)) return null;
                var bag = hanger.childItem;
                if (!(bag?.contentWindow?.child is GameInventory storage) ||
                    !GeneralHelper.MayPlayerInsertInto(bag)) continue;
                var slot = storage.TryFindOneValidInventorySlot(item);
                if (slot != null && slot.IsValid()) return slot;
            }
            return null;
        }

        [HarmonyPostfix, HarmonyPatch(nameof(GameItem.MayHaveValidInventorySlot))]
        private static void MayStore(GameItem __instance, GameItem item, ref bool __result)
        {
            if (!__result) __result = FindBackpackSlot(__instance, item) != null;
        }

        [HarmonyPostfix, HarmonyPatch(nameof(GameItem.TryFindOneValidInventorySlot))]
        private static void FindSlot(GameItem __instance, GameItem item, ref SlotMarker __result)
        {
            if (__result == null || !__result.IsValid())
                __result = FindBackpackSlot(__instance, item) ?? __result;
        }
    }
}
