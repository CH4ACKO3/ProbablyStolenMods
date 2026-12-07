using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;

namespace SecondScreen
{
    // Only these native input paths need display-local geometry. UI raycasts still use desktop coordinates.
    [HarmonyPatch]
    internal static class PointerCalls
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(InputActionManager), "Update");
            foreach (var name in new[] { "OnEventPress", "ComputeBandItems", "UpdateDropTarget", "EndGroupDrag" })
                yield return AccessTools.Method(typeof(ItemMultiSelectHandler), name);
            yield return AccessTools.Method(typeof(ItemMouseDragHandler), "OnEventPress");
            yield return AccessTools.Method(typeof(ItemMouseDragHandler), "OnEventMouseScroll");
            yield return AccessTools.Method(typeof(ItemMouseDragHandler), "OnEventUpdate");
            yield return AccessTools.Method(typeof(ItemMouseDragHandler), "Drag");
            yield return AccessTools.Method(typeof(ItemMouseDragHandler), "EndDrag");
            yield return AccessTools.Method(typeof(ItemSelectHandler), "UpdateEquipCursorPosition");
            yield return AccessTools.Method(typeof(ItemSelectHandler), "OnEventPress");
            yield return AccessTools.Method(typeof(ItemSelectHandler), "OnEventUpdate");
            yield return AccessTools.Method(typeof(ItemMouseDoubleClickHandler), "OnEventPress");
            yield return AccessTools.Method(typeof(ItemMouseDoubleClickHandler), "OnEventRelease");
            yield return AccessTools.Method(typeof(ItemMouseDoubleClickHandler), "OnEventUpdate");
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var getter = AccessTools.PropertyGetter(typeof(Input), "mousePosition");
            var replacement = AccessTools.Method(typeof(Desktop), nameof(Desktop.MousePosition));
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(getter)) { instruction.opcode = OpCodes.Call; instruction.operand = replacement; }
                yield return instruction;
            }
        }
    }

    [HarmonyPatch(typeof(ItemSelectHandler), "UpdateEquipCursorPosition")]
    internal static class EquippedToolCursor
    {
        private static TreeNodeRender secondaryCursor;

        private static void Prefix(TreeNodeRender ___equipCursor)
        {
            if (!Desktop.Active || ___equipCursor == null) return;
            Desktop.SamplePointer();
            var root = Desktop.PointerDisplay == 1 ? Desktop.OverlayRoot : RenderHandler.current.overlayRoot;
            if (___equipCursor.parent != root) ___equipCursor.SetParent(root, false);
            secondaryCursor = Desktop.PointerDisplay == 1 ? ___equipCursor : null;
        }

        internal static void Return()
        {
            if (secondaryCursor != null && RenderHandler.current?.overlayRoot != null)
                secondaryCursor.SetParent(RenderHandler.current.overlayRoot, false);
            secondaryCursor = null;
        }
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

    // Some window controls use the desktop mouse directly for hit tests and drag offsets.
    [HarmonyPatch]
    internal static class SecondaryControlPointer
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(RectTransformUtility), nameof(RectTransformUtility.RectangleContainsScreenPoint),
                new[] { typeof(RectTransform), typeof(Vector2), typeof(Camera), typeof(Vector4) });
            yield return AccessTools.Method(typeof(RectTransformUtility), nameof(RectTransformUtility.ScreenPointToWorldPointInRectangle));
        }

        private static void Prefix(RectTransform rect, ref Vector2 screenPoint) => Desktop.LocalizePointer(rect, ref screenPoint);
    }

    [HarmonyPatch(typeof(EventSystem), nameof(EventSystem.RaycastAll))]
    internal static class PointerRaycast
    {
        internal struct State { public bool Changed; public Vector2 Position; }
        private static void Prefix(PointerEventData eventData, out State __state)
        {
            __state = default;
            if (!Desktop.Active || eventData.pointerId >= 0) return;
            Desktop.SamplePointer();
            if (!GroupSelection.SamplingBand && eventData.position != (Vector2)Desktop.Pointer && eventData.position != (Vector2)Desktop.RawPointer) return;
            __state = new State { Changed = true, Position = eventData.position };
            eventData.position = GroupSelection.SamplingBand
                ? eventData.position + (Vector2)(Desktop.RawPointer - Desktop.Pointer)
                : (Vector2)Desktop.RawPointer;
        }
        private static void Postfix(List<RaycastResult> raycastResults, State __state)
        {
            if (!__state.Changed) return;
            bool blocked = Desktop.PointerDisplay == 1 && InputGuard.SecondaryBlocked();
            var drag = ItemMouseDragHandler.current;
            var preview = drag != null && drag.IsDraggingItem && drag.GetCurrentItem() is GameItemElement item &&
                !item.IsDestroyed() && item.fakeMiddle != null ? item.fakeMiddle.transform : null;
            // Tool handlers that raycast without an ignore argument must also see through the preview.
            raycastResults.RemoveAll(hit => blocked || Desktop.PointerDisplay > 1 || hit.displayIndex != Desktop.PointerDisplay ||
                (preview != null && hit.gameObject.transform.IsChildOf(preview)));
        }
        private static void Finalizer(PointerEventData eventData, State __state)
        {
            if (__state.Changed) eventData.position = __state.Position;
        }
    }

    [HarmonyPatch]
    internal static class NodePointer
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(TreeNodeRender), "OnPointerDown");
            yield return AccessTools.Method(typeof(TreeNodeRender), "OnPointerUp");
            yield return AccessTools.Method(typeof(TreeNodeRender), "OnPointerClick");
            yield return AccessTools.Method(typeof(TreeNodeRender), "OnPointerDoubleClick");
            yield return AccessTools.Method(typeof(TreeNodeRender), "OnPointerMove");
            yield return AccessTools.Method(typeof(TreeNodeRender), "OnPointerEnter");
            yield return AccessTools.Method(typeof(TreeNodeRender), "OnPointerExit");
            yield return AccessTools.Method(typeof(TreeNodeRender), "OnInitializePotentialDrag");
            yield return AccessTools.Method(typeof(TreeNodeRender), "OnBeginDrag");
            yield return AccessTools.Method(typeof(TreeNodeRender), "OnDrag");
            yield return AccessTools.Method(typeof(TreeNodeRender), "OnEndDrag");
            yield return AccessTools.Method(typeof(TreeNodeRender), "OnDrop");
            yield return AccessTools.Method(typeof(TreeNodeRender), "OnScroll");
        }
        private static void Prefix(PointerEventData eventData, out Vector2 __state)
        {
            __state = eventData.position;
            if (!Desktop.Active || eventData.pointerId >= 0) return;
            Desktop.SamplePointer();
            eventData.position = Desktop.Pointer;
        }
        private static void Finalizer(PointerEventData eventData, Vector2 __state) => eventData.position = __state;
    }

    [HarmonyPatch(typeof(ItemMouseDragHandler), "Drag")]
    internal static class DragPointer
    {
        [HarmonyPriority(Priority.First)]
        private static void Prefix(ref Vector3 mouseDelta)
        {
            if (!Desktop.Active) return;
            Desktop.PositionGhost();
            mouseDelta = Vector3.zero;
        }
    }

    [HarmonyPatch(typeof(TreeNodeRender), nameof(TreeNodeRender.SetParent), typeof(TreeNodeRender), typeof(bool))]
    internal static class ItemCanvasScale
    {
        private static void Prefix(TreeNodeRender __instance, TreeNodeRender parent, bool worldPositionStays,
            out Vector3? __state)
        {
            __state = null;
            if (!worldPositionStays || !Desktop.Active || parent == null) return;
            // The game stages inventory items and drag previews on main-canvas roots during a transfer.
            bool item = __instance.element is GameItemElement && parent == RenderHandler.current.tempRoot;
            bool preview = (parent == RenderHandler.current.overlayRoot &&
                (__instance.parent == Desktop.OverlayRoot ||
                 (__instance.parent?.element is GameItemElement source && source.fakeMiddle == __instance))) ||
                (parent.element is GameItemElement owner && owner.fakeMiddle == __instance);
            if ((item || preview) && Desktop.IsSecondary(__instance.transform) != Desktop.IsSecondary(parent.transform))
                __state = __instance.rectTransform.localScale;
        }

        private static void Postfix(TreeNodeRender __instance, Vector3? __state)
        {
            if (__state.HasValue) __instance.rectTransform.localScale = __state.Value;
        }
    }

    [HarmonyPatch(typeof(ItemMouseDragHandler), "EndDrag")]
    internal static class ReleasePointer
    {
        private static readonly Action<ItemMouseDragHandler, Vector3> Drag =
            (Action<ItemMouseDragHandler, Vector3>)AccessTools.Method(typeof(ItemMouseDragHandler), "Drag")
                .CreateDelegate(typeof(Action<ItemMouseDragHandler, Vector3>));

        [HarmonyPriority(Priority.First)]
        [HarmonyBefore("mod.ch4acko3_right_click_close", "mod.quick_replace", "Pen_mod_QoL_Tweaks.patches")]
        private static void Prefix(ItemMouseDragHandler __instance, ref bool cancelled,
            ref GameItem ___lastItem, ref GameInventory ___lastInventory)
        {
            if (!Desktop.Active || cancelled || !__instance.IsDraggingItem) return;
            Desktop.SamplePointer();
            bool outside = !Desktop.OnPanelDisplay() || (Desktop.PointerDisplay == 1 && InputGuard.SecondaryBlocked());
            if (outside) { ___lastItem = null; ___lastInventory = null; cancelled = true; }
            else Drag(__instance, Vector3.zero);
        }
    }
}
