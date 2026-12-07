using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;

namespace WindowViews
{
    internal static class ViewDrag
    {
        private static readonly System.Reflection.FieldInfo Background = AccessTools.Field(typeof(PixelWindow), "background");
        private static TreeNodeRender handle;
        internal static PixelWindow Carried => handle?.parent?.window is PixelWindow w && w.IsVisible() && PanelViews.Owned(w) ? w : null;
        internal static void Clear() => handle = null;

        [HarmonyPatch(typeof(TreeNodeRender), nameof(TreeNodeRender.OnBeginDrag))]
        private static class Begin
        {
            private static void Postfix(TreeNodeRender __instance, PointerEventData eventData, bool __runOriginal)
            {
                var w = __instance.parent?.window;
                handle = __runOriginal && eventData.pointerId < 0 && eventData.button == PointerEventData.InputButton.Left &&
                    eventData.selectedObject != __instance.gameObject && PanelViews.Owned(w) &&
                    (TreeNodeRender)Background.GetValue(w) == __instance ? __instance : null;
            }
        }
        [HarmonyPatch(typeof(TreeNodeRender), nameof(TreeNodeRender.OnEndDrag))]
        private static class End
        {
            private static void Prefix(TreeNodeRender __instance)
            {
                if (handle != __instance) return;
                ViewPicker.EndDrop(false);
                Clear();
            }
        }
        [HarmonyPatch(typeof(ItemMouseDragHandler), "StartDrag")]
        private static class BeginItem
        {
            private static void Prefix() => ViewPicker.RefreshItemDrop = false;
        }
        [HarmonyPatch(typeof(ItemMouseDragHandler), "EndDrag")]
        private static class EndItem
        {
            private static readonly Action<ItemMouseDragHandler, Vector3> Drag =
                (Action<ItemMouseDragHandler, Vector3>)AccessTools.Method(typeof(ItemMouseDragHandler), "Drag")
                    .CreateDelegate(typeof(Action<ItemMouseDragHandler, Vector3>));
            [HarmonyPriority(Priority.First)]
            [HarmonyBefore("mod.ch4acko3_second_screen_prototype", "mod.ch4acko3_right_click_close", "mod.quick_replace", "Pen_mod_QoL_Tweaks.patches")]
            private static void Prefix(ItemMouseDragHandler __instance, bool cancelled)
            {
                ViewPicker.EndDrop(cancelled);
                if (ViewPicker.RefreshItemDrop && !cancelled && __instance.IsDraggingItem && !DisplayLink.Active)
                    Drag(__instance, Vector3.zero);
                ViewPicker.RefreshItemDrop = false;
            }
        }
        [HarmonyPatch(typeof(ItemMultiSelectHandler), "OnEventRelease")]
        private static class EndGroup
        {
            [HarmonyPriority(Priority.First)]
            [HarmonyBefore("mod.ch4acko3_second_screen_prototype")]
            private static void Prefix(ItemMultiSelectHandler __instance, ISet<KeyCode> keysReleased)
            {
                if (__instance.IsGroupDragging && keysReleased.Contains(__instance.key)) ViewPicker.EndDrop(false);
            }
        }
    }
}
