using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace RightClickClose
{
    internal static class LiquidShortcuts
    {
        private static bool checking;

        internal static bool Live(GameItem item) => item is GameItemElement element && !element.IsDestroyed();

        internal static GameItem Container(GameItem item)
        {
            if (item.IsTag("LIQUID_CONTAINER_TAG")) return item;
            if (!item.IsGameItemType("MACHINE") || !(item.contentWindow?.child is MachineryPanelRow row)) return null;
            GameItem found = null;
            var storage = new List<GraphNodeStorage>();
            foreach (var panel in row.Panels)
            {
                if (panel.isHidden || panel.role == "power" || panel.role == "module") continue;
                storage.Clear();
                panel.CollectStorage(storage);
                foreach (var node in storage)
                {
                    if (!(node is GameInventory inventory)) continue;
                    foreach (var child in inventory.childItems)
                    {
                        if (!child.IsTag("LIQUID_CONTAINER_TAG")) continue;
                        if (found != null && found != child) return null;
                        found = child;
                    }
                }
            }
            return found;
        }

        internal static bool Plan(GameItem source, GameItem target, out GameItem from, out GameItem to, out bool filter)
        {
            from = to = null;
            filter = false;
            if (checking || !Mod.Enabled || source == null || target == null || source == target ||
                Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt) ||
                (!source.IsTag("LIQUID_CONTAINER_TAG") && !source.IsGameItemType("MACHINE")) ||
                (!target.IsTag("LIQUID_CONTAINER_TAG") && !target.IsGameItemType("MACHINE") && !WaterHelper.IsFaucet(target)) ||
                !Live(source) || !Live(target) || source.forceDisableUse ||
                !GeneralHelper.IsItemEffectivelyOwned(source) ||
                (!WaterHelper.IsFaucet(target) && !GeneralHelper.IsItemEffectivelyOwned(target)) ||
                GeneralHelper.IsDisplayOnly(source) || GeneralHelper.IsDisplayOnly(target) ||
                NegociationUIManager.IsTradeLocked() || MachineStorageCoordinator.IsBusy || HopperHelper.IsBusy ||
                ItemMultiSelectHandler.current?.IsGroupDragging == true ||
                (GameMaster.current != null && !GameMaster.current.InCombat() && !source.canUseOutsideCombat)) return false;
            checking = true;
            try
            {
                from = Container(source);
                if (WaterHelper.IsFaucet(target))
                {
                    to = target;
                    // Use the installed container's native faucet action, including other mods' water processing.
                    return from != null && from != source && Live(from) && WaterHelper.CanUseWaterContainer(from) &&
                        WaterHelper.GetFreeCapacity(from) > 0 && !(source.MayTarget(target) && source.CanTarget(target)) &&
                        from.MayTarget(target) && from.CanTarget(target);
                }
                to = Container(target);
                if (from == null || to == null || from == to || !WaterHelper.CanUseWaterContainer(from) ||
                    !WaterHelper.CanUseWaterContainer(to)) return false;
                // Empty machine slots still install containers; Alt retains replacement/installation.
                if (target.MayStack(source) || (target == to && GeneralHelper.MayPlayerInsertInto(target) &&
                    target.MayHaveValidInventorySlot(source))) return false;
                filter = source == from && source.identifier == "water_pitcher" && WaterHelper.IsEmpty(source) &&
                    WaterHelper.GetFilterItem(source) is GameItem cartridge && cartridge.identifier != "uv_filter" &&
                    cartridge.IsTag("WATER_FILTER") && DurabilityHelper.GetRealDurability(cartridge) > 0 &&
                    !WaterHelper.IsEmpty(to) && !to.IsTag("WINE_CONTAINER_TAG");
                if (filter) return from.MayTarget(to) && from.CanTarget(to) && !FilterBatch.Busy;
                if (source == from && target == to)
                {
                    // Filled containers still pour normally; droppers already draw through their native action.
                    if (!WaterHelper.IsEmpty(from) || from.IsTag("LIQUID_CONTAINER_DROPPER_TAG")) return false;
                }
                else if (source.MayTarget(target) && source.CanTarget(target)) return false;
                if (WaterHelper.IsEmpty(from)) (from, to) = (to, from);
                return !WaterHelper.IsEmpty(from) && WaterHelper.GetFreeCapacity(to) > 0 &&
                    from.MayTarget(to) && from.CanTarget(to);
            }
            finally { checking = false; }
        }

        internal static bool Execute(GameItem source, GameItem target)
        {
            if (!Plan(source, target, out var from, out var to, out bool filter)) return false;
            if (filter) FilterBatch.BeginFiltering(from, to);
            else from.Target(to);
            return true;
        }
    }

    [HarmonyPatch(typeof(GameItem), "MayHaveValidInventorySlot")]
    internal static class LiquidDragPlacement
    {
        private static void Postfix(GameItem __instance, GameItem item, ref bool __result)
        {
            if (__result && LiquidGroupDrag.IsSelected(item) && LiquidGroupDrag.TryPlan(__instance, out _, out _))
                __result = false;
            if (__result && ItemMouseDragHandler.current?.IsDraggingItem == true &&
                ItemMouseDragHandler.current.GetCurrentItem() == item &&
                LiquidShortcuts.Plan(item, __instance, out _, out _, out _)) __result = false;
        }
    }

    [HarmonyPatch(typeof(GameItem), "MayTarget")]
    internal static class LiquidDragMayTarget
    {
        private static void Postfix(GameItem __instance, GameItem targetItem, ref bool __result)
        {
            if (LiquidGroupDrag.IsSelected(__instance))
            {
                if (LiquidGroupDrag.TryPlan(targetItem, out var container, out bool pour))
                    __result = LiquidGroupDrag.PlanTransfer(__instance, targetItem, container, pour, out _, out _);
                return;
            }
            if (!__result && ItemMouseDragHandler.current?.IsDraggingItem == true &&
                ItemMouseDragHandler.current.GetCurrentItem() == __instance)
                __result = LiquidShortcuts.Plan(__instance, targetItem, out _, out _, out _);
        }
    }

    [HarmonyPatch(typeof(GameItem), "CanTarget")]
    internal static class LiquidDragCanTarget
    {
        private static void Postfix(GameItem __instance, GameItem targetItem, ref bool __result)
        {
            if (LiquidGroupDrag.IsSelected(__instance))
            {
                if (LiquidGroupDrag.TryPlan(targetItem, out var container, out bool pour))
                    __result = LiquidGroupDrag.PlanTransfer(__instance, targetItem, container, pour, out _, out _);
                return;
            }
            if (!__result && ItemMouseDragHandler.current?.IsDraggingItem == true &&
                ItemMouseDragHandler.current.GetCurrentItem() == __instance)
                __result = LiquidShortcuts.Plan(__instance, targetItem, out _, out _, out _);
        }
    }

    [HarmonyPatch(typeof(ItemMouseDragHandler), "EndDrag")]
    internal static class LiquidDragRelease
    {
        [HarmonyPriority(Priority.First), HarmonyBefore("mod.quick_replace", "Pen_mod_QoL_Tweaks.patches")]
        private static void Prefix(ItemMouseDragHandler __instance, ref bool cancelled,
            ref GameItem ___lastItem, ref GameInventory ___lastInventory)
        {
            if (cancelled || !__instance.IsDraggingItem ||
                !LiquidShortcuts.Plan(__instance.GetCurrentItem(), ___lastItem, out _, out _, out _)) return;
            var target = ___lastItem;
            // Leave native drag cleanup running, but never also insert/replace the poured item.
            cancelled = true;
            ___lastItem = null;
            ___lastInventory = null;
            try { LiquidShortcuts.Execute(__instance.GetCurrentItem(), target); }
            catch (Exception error) { Debug.LogException(error); }
        }
    }
}
