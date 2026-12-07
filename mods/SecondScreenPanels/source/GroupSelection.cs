using ProbablyStolenMods;
using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace SecondScreen
{
    internal static class GroupSelection
    {
        // Values from ItemMultiSelectHandler.State used by its Harmony field binding.
        private const int PendingBand = 1, Banding = 2;
        private static int origin;
        private static TreeNodeRender band;
        internal static bool SamplingBand;
        private static readonly Action<ItemMultiSelectHandler> RefreshTarget =
            (Action<ItemMultiSelectHandler>)AccessTools.Method(typeof(ItemMultiSelectHandler), "UpdateDropTarget")
                .CreateDelegate(typeof(Action<ItemMultiSelectHandler>));

        private static TreeNodeRender Root(int display) =>
            display == 1 ? Desktop.OverlayRoot : RenderHandler.current.overlayRoot;

        internal static void ReturnBand()
        {
            if (band != null && Desktop.IsSecondary(band.transform) && RenderHandler.current?.overlayRoot != null)
                band.SetParent(RenderHandler.current.overlayRoot, false);
            band = null;
        }

        [HarmonyPatch(typeof(ItemMultiSelectHandler), "OnEventPress")]
        private static class Press
        {
            private static bool Prefix(ItemMultiSelectHandler __instance, ISet<KeyCode> keysPressed)
            {
                if (!Desktop.Active || !keysPressed.Contains(__instance.key)) return true;
                Desktop.SamplePointer();
                origin = Desktop.PointerDisplay;
                return Desktop.OnPanelDisplay() && (origin != 1 || !InputGuard.SecondaryBlocked());
            }
        }

        [HarmonyPatch(typeof(ItemMultiSelectHandler), "OnEventMouseMove")]
        private static class MoveBand
        {
            private static bool Prefix(ItemMultiSelectHandler __instance, int ___state)
            {
                if (!Desktop.Active || (___state != PendingBand && ___state != Banding)) return true;
                Desktop.SamplePointer();
                if (Desktop.PointerDisplay == origin) return true;
                __instance.Cancel();
                return false;
            }
        }

        [HarmonyPatch(typeof(ItemMultiSelectHandler), "EnsureBandNode")]
        private static class BandParent
        {
            private static void Postfix(TreeNodeRender ___bandNode)
            {
                if (!Desktop.Active || ___bandNode == null) return;
                band = ___bandNode;
                var parent = Root(origin);
                if (band.parent != parent) band.SetParent(parent, false);
            }
        }

        [HarmonyPatch(typeof(ItemMultiSelectHandler), "UpdateBand")]
        private static class BandCoordinates
        {
            private static TreeNodeRender Parent(TreeNodeRender main) => Desktop.Active ? Root(origin) : main;
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var field = AccessTools.Field(typeof(RenderHandler), "overlayRoot");
                foreach (var instruction in instructions)
                {
                    yield return instruction;
                    if (instruction.LoadsField(field))
                        yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(BandCoordinates), nameof(Parent)));
                }
            }
        }

        [HarmonyPatch(typeof(ItemMultiSelectHandler), "ComputeBandItems")]
        private static class BandHits
        {
            private static void Prefix() => SamplingBand = Desktop.Active;
            private static void Finalizer() => SamplingBand = false;
        }

        [HarmonyPatch(typeof(ItemMultiSelectHandler), "StartGroupDrag")]
        private static class Start
        {
            private static void Postfix(ItemMultiSelectHandler __instance, List<GameItemElement> ___selectedItems,
                Dictionary<GameItemElement, Vector2> ___dragOffsets, Vector3 ___pressPosition)
            {
                if (!Desktop.Active || !__instance.IsGroupDragging) return;
                Desktop.SamplePointer();
                var root = Root(origin).rectTransform;
                var anchor = root.InverseTransformPoint(origin == Desktop.PointerDisplay ? Desktop.Pointer : ___pressPosition);
                foreach (var item in ___selectedItems)
                    ___dragOffsets[item] = root.InverseTransformPoint(item.GetRotatorCenteredPosition()) - anchor;
                Place(___dragOffsets);
            }
        }

        private static void Place(Dictionary<GameItemElement, Vector2> offsets)
        {
            Desktop.SamplePointer();
            if (!Desktop.OnPanelDisplay()) return;
            var root = Root(Desktop.PointerDisplay);
            Vector2 pointer = root.rectTransform.InverseTransformPoint(Desktop.Pointer);
            foreach (var entry in offsets)
            {
                var item = entry.Key;
                if (item.IsDestroyed()) continue;
                if (item.fakeMiddle.parent != root) item.fakeMiddle.SetParent(root, false);
                var position = pointer + entry.Value;
                item.SetCenteredPosition(position.x, position.y);
            }
        }

        [HarmonyPatch(typeof(ItemMultiSelectHandler), "MoveGhosts")]
        private static class Move
        {
            private static bool Prefix(Dictionary<GameItemElement, Vector2> ___dragOffsets)
            {
                if (!Desktop.Active) return true;
                Place(___dragOffsets);
                return false;
            }
        }

        [HarmonyPatch(typeof(ItemMultiSelectHandler), "OnEventRelease")]
        private static class Release
        {
            private static bool Prefix(ItemMultiSelectHandler __instance, ISet<KeyCode> keysReleased,
                Dictionary<GameItemElement, Vector2> ___dragOffsets, int ___state)
            {
                if (!Desktop.Active || !keysReleased.Contains(__instance.key)) return true;
                Desktop.SamplePointer();
                if (!Desktop.OnPanelDisplay() || (Desktop.PointerDisplay == 1 && InputGuard.SecondaryBlocked()) ||
                    ((___state == PendingBand || ___state == Banding) && Desktop.PointerDisplay != origin))
                {
                    __instance.Cancel();
                    return false;
                }
                if (__instance.IsGroupDragging)
                {
                    Place(___dragOffsets);
                    RefreshTarget(__instance);
                }
                return true;
            }
        }

        [HarmonyPatch(typeof(ItemMultiSelectHandler), "RestoreLiveGhost")]
        private static class Restore
        {
            private static void Prefix(GameItemElement element)
            {
                if (Desktop.Active && element != null && !element.IsDestroyed() && element.fakeMiddle.parent == Desktop.OverlayRoot)
                    element.fakeMiddle.SetParent(RenderHandler.current.overlayRoot, false);
            }
        }
    }
}
