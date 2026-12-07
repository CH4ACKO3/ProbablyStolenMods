using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace RightClickClose
{
    [HarmonyPatch(typeof(ItemMultiSelectHandler), "EndGroupDrag")]
    internal static class LiquidGroupDrag
    {
        private static readonly FieldInfo SelectedItems = AccessTools.Field(typeof(ItemMultiSelectHandler), "selectedItems");
        private static bool checking;

        private static List<GameItemElement> Selected(ItemMultiSelectHandler selection)
            => (List<GameItemElement>)SelectedItems.GetValue(selection);

        internal static bool IsSelected(GameItem item) => !checking &&
            ItemMultiSelectHandler.current?.IsGroupDraggingItem(item) == true;

        internal static bool TryPlan(GameItem target, out GameItem container, out bool pour)
        {
            container = null;
            pour = false;
            var selection = ItemMultiSelectHandler.current;
            if (checking || !Mod.Enabled || selection == null || !selection.IsGroupDragging ||
                Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt) ||
                target == null || !LiquidShortcuts.Live(target) || GeneralHelper.IsDisplayOnly(target) ||
                NegociationUIManager.IsTradeLocked() || MachineStorageCoordinator.IsBusy || HopperHelper.IsBusy ||
                FilterBatch.Busy) return false;
            var items = Selected(selection);
            if (items.Count == 0) return false;
            bool faucet = WaterHelper.IsFaucet(target);
            if (!faucet && !GeneralHelper.IsItemEffectivelyOwned(target)) return false;
            container = faucet ? target : LiquidShortcuts.Container(target);
            // An empty machine slot keeps its native installation behavior.
            if (container == null || !LiquidShortcuts.Live(container)) return false;
            foreach (var item in items)
            {
                if (!LiquidShortcuts.Live(item) || !item.IsTag("LIQUID_CONTAINER_TAG") ||
                    item == target || item == container) return false;
                pour |= !WaterHelper.IsEmpty(item);
            }
            return true;
        }

        internal static bool PlanTransfer(GameItem source, GameItem target, GameItem container, bool pour,
            out GameItem from, out GameItem to)
        {
            from = to = null;
            if (!LiquidShortcuts.Live(source) || !LiquidShortcuts.Live(target) || !LiquidShortcuts.Live(container) ||
                source.forceDisableUse || GeneralHelper.IsDisplayOnly(source) ||
                !GeneralHelper.IsItemEffectivelyOwned(source) || !WaterHelper.CanUseWaterContainer(source) ||
                (GameMaster.current != null && !GameMaster.current.InCombat() && !source.canUseOutsideCombat)) return false;
            checking = true;
            try
            {
                if (WaterHelper.IsFaucet(target))
                {
                    from = source;
                    to = target;
                    return !pour && WaterHelper.GetFreeCapacity(source) > 0 && source.MayTarget(target) && source.CanTarget(target);
                }
                if (!WaterHelper.CanUseWaterContainer(container) ||
                    !GeneralHelper.IsItemEffectivelyOwned(target) || GeneralHelper.IsDisplayOnly(target)) return false;
                from = pour ? source : container;
                to = pour ? container : source;
                return from != to && !WaterHelper.IsEmpty(from) && WaterHelper.GetFreeCapacity(to) > 0 &&
                    from.MayTarget(to) && from.CanTarget(to);
            }
            finally { checking = false; }
        }

        [HarmonyPriority(Priority.First), HarmonyBefore("mod.quick_replace", "Pen_mod_QoL_Tweaks.patches")]
        private static bool Prefix(ItemMultiSelectHandler __instance)
        {
            var target = RenderHandler.RaycastElement<GameItem>(Input.mousePosition);
            if (!TryPlan(target, out var container, out bool pour)) return true;
            // Keep the direction fixed even after earlier pours empty the selected bottles.
            var moves = Selected(__instance).ConvertAll(item => (Item: item, Home: item.parentInventory));
            var targetHome = target.parentInventory;
            var containerHome = container.parentInventory;
            try
            {
                foreach (var move in moves)
                {
                    if (!Mod.Enabled || !LiquidShortcuts.Live(target) || !LiquidShortcuts.Live(container) ||
                        target.parentInventory != targetHome || container.parentInventory != containerHome ||
                        NegociationUIManager.IsTradeLocked() || MachineStorageCoordinator.IsBusy || HopperHelper.IsBusy ||
                        FilterBatch.Busy || (!WaterHelper.IsFaucet(target) && LiquidShortcuts.Container(target) != container)) break;
                    if (!LiquidShortcuts.Live(move.Item) || move.Item.parentInventory != move.Home ||
                        !move.Item.MayRemove() || move.Item.MaxNumRemove() < 1 ||
                        !PlanTransfer(move.Item, target, container, pour, out var from, out var to)) continue;
                    // Native targeting retains liquid composition, filters, temperature and other mods' hooks.
                    checking = true;
                    try { from.Target(to); }
                    finally { checking = false; }
                }
            }
            catch (Exception error) { Debug.LogException(error); }
            finally { __instance.Cancel(); }
            return false;
        }
    }
}
