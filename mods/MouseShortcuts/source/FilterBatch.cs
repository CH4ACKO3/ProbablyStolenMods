using System;
using System.Collections;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace RightClickClose
{
    internal sealed class FilterBatch : MonoBehaviour
    {
        private static FilterBatch active;
        internal static bool Busy => active != null;

        internal static void BeginFiltering(GameItem pitcher, GameItem tank)
        {
            if (!Busy) new GameObject("MouseShortcuts.FilterBatch").AddComponent<FilterBatch>().Begin(pitcher, tank);
        }

        private void Begin(GameItem pitcher, GameItem tank)
        {
            active = this;
            StartCoroutine(Run(pitcher, tank));
        }
        private void OnDestroy() { if (active == this) active = null; }

        private static bool CanCalculate(GameItem tank)
            => WaterHelper.GetFilterItem(tank) == null &&
                Liquid.Liquids.All(liquid => liquid.filterVolumeRemoved > 0 && liquid.filterDurabilityUsage > 0 &&
                    liquid.filterMinimumPurity >= 0 && liquid.filterMinimumPurity <= 1) &&
                !Harmony.GetAllPatchedMethods().Any(method => method.DeclaringType == typeof(WaterHelper) ||
                    method.DeclaringType == typeof(DurabilityHelper) || method.DeclaringType == typeof(WaterFeatureHelper) ||
                    method.DeclaringType == typeof(ChemicalHelper) || method.Name == "ModifyTag");

        private IEnumerator Run(GameItem pitcher, GameItem tank)
        {
            try
            {
                var filter = WaterHelper.GetFilterItem(pitcher);
                var pitcherHome = pitcher.parentInventory;
                var tankHome = tank.parentInventory;
                // The first native round also carries over temperature, discovery and container metadata.
                bool calculate = CanCalculate(tank);
                float frameStart = Time.realtimeSinceStartup;
                for (int round = 0; round < 10000; round++)
                {
                    if (!Mod.Enabled || !LiquidShortcuts.Live(pitcher) || !LiquidShortcuts.Live(tank) ||
                        pitcher.parentInventory != pitcherHome || tank.parentInventory != tankHome ||
                        !WaterHelper.CanUseWaterContainer(pitcher) || !WaterHelper.CanUseWaterContainer(tank) ||
                        WaterHelper.GetFilterItem(pitcher) != filter || filter == null ||
                        DurabilityHelper.GetRealDurability(filter) <= 0 || !WaterHelper.IsEmpty(pitcher)) yield break;
                    var before = WaterHelper.GetLiquidParts(tank);
                    WaterHelper.TransferLiquid(tank, pitcher);
                    WaterHelper.TransferLiquid(pitcher, tank);
                    WaterHelper.UpdateWaterBottleSound(pitcher);
                    WaterHelper.UpdateWaterBottleSound(tank);
                    if (!WaterHelper.IsEmpty(pitcher) || before.SequenceEqual(WaterHelper.GetLiquidParts(tank))) yield break;
                    if (round == 0) AudioHelper.UseWaterFilter();
                    if (calculate && WaterHelper.GetFilterItem(pitcher) == filter)
                    {
                        if (Calculate(pitcher, tank, filter)) yield break;
                        calculate = false;
                    }
                    if (Time.realtimeSinceStartup - frameStart >= 0.002f)
                    {
                        yield return null;
                        frameStart = Time.realtimeSinceStartup;
                    }
                }
                Debug.LogWarning("[RightClickClose] Filtering stopped: modified liquid rules did not converge within 10000 rounds.");
            }
            finally { if (active == this) active = null; Destroy(gameObject); }
        }

        // Work on integer quantities, not scene objects. Each step matches one pitcher-sized sample.
        internal static bool Calculate(GameItem pitcher, GameItem tank, GameItem filter)
        {
            var parts = WaterHelper.GetLiquidParts(tank);
            int initialDurability = DurabilityHelper.GetRealDurability(filter);
            int durability = initialDurability;
            int capacity = pitcher.ReadTagInt("LIQUID_CONTAINER_CAPACITY");
            int size = filter.ReadTagInt("FILTER_SIZE_TAG");
            if (capacity <= 0 || durability <= 0) return true;
            for (int round = 0; durability > 0; round++)
            {
                // Unusual modded capacities/durability use the time-sliced native path instead.
                if (round == 10000) return false;
                var sample = WaterHelper.SplitProportionally(parts, capacity);
                bool changed = false;
                for (int i = 0; i < parts.Length && durability > 0; i++)
                {
                    var liquid = Liquid.Liquids[i];
                    if (liquid.identifier == "microbe" || size > liquid.particleSize || sample[i] <= 0 ||
                        liquid.filterVolumeRemoved <= 0 || liquid.filterDurabilityUsage <= 0) continue;
                    int floor = (int)(sample[i] * liquid.filterMinimumPurity);
                    long removable = Math.Max(0, sample[i] - floor);
                    long steps = Math.Min(10000, Math.Min(
                        (removable + liquid.filterVolumeRemoved - 1) / liquid.filterVolumeRemoved,
                        ((long)durability + liquid.filterDurabilityUsage - 1) / liquid.filterDurabilityUsage));
                    int removed = (int)Math.Min(removable, steps * liquid.filterVolumeRemoved);
                    parts[i] -= removed;
                    durability = (int)Math.Max(0, durability - steps * liquid.filterDurabilityUsage);
                    changed |= removed > 0;
                }
                if (!changed) break;
            }
            for (int i = 0; i < parts.Length; i++)
            {
                int amount = parts[i];
                tank.ModifyTag(Liquid.Liquids[i].currentPart, state => state.Enable().SetInt(amount), skipValidate: true);
            }
            DurabilityHelper.ChangeDurability(filter, durability - initialDurability);
            WaterFeatureHelper.OnLiquidContainerPourOutOf(tank);
            WaterHelper.UpdateWaterBottleSound(tank);
            return true;
        }
    }
}
