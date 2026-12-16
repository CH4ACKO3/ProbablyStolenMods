using ProbablyStolenMods;
using System;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;

namespace SecondScreen
{
    [HarmonyPatch(typeof(CustomUIWindow), nameof(CustomUIWindow.Close))]
    internal static class CustomWindowClosed
    {
        private static void Prefix(CustomUIWindow __instance) => SecondScreenApi.Unregister(__instance);
    }

    internal static class CustomWindowDrag
    {
        private static RectTransform dragging;
        private static Vector3 grabPoint;

        private static readonly Action<UIDragHandler> Undock =
            (Action<UIDragHandler>)AccessTools.Method(typeof(UIDragHandler), "RestoreFromDock")
                .CreateDelegate(typeof(Action<UIDragHandler>));

        internal static void Prepare(RectTransform rect)
        {
            var drag = rect.GetComponent<UIDragHandler>();
            if (drag != null) Undock(drag);
        }

        [HarmonyPatch(typeof(UIDragHandler), "EnsurePanelDock")]
        private static class Dock
        {
            private static bool Prefix(UIDragHandler __instance) =>
                !Desktop.Active || !SecondScreenApi.RegisteredCustom(__instance.transform as RectTransform);
        }

        [HarmonyPatch(typeof(UIDragHandler), nameof(UIDragHandler.OnBeginDrag))]
        private static class Begin
        {
            private static void Postfix(UIDragHandler __instance, PointerEventData eventData)
            {
                dragging = null;
                var rect = __instance.transform as RectTransform;
                if (!Desktop.Active || !SecondScreenApi.RegisteredCustom(rect) || !__instance.CanDrag() ||
                    eventData.pointerId >= 0 || eventData.button != PointerEventData.InputButton.Left) return;
                var press = Display.RelativeMouseAt(eventData.pressPosition);
                int display = Desktop.IsSecondary(rect) ? 1 : 0;
                if (Desktop.LogicalDisplay((int)press.z) != display) return;
                grabPoint = rect.InverseTransformPoint(display == 1 ? new Vector2(press.x, press.y) : eventData.pressPosition);
                dragging = rect;
            }
        }

        private static bool Position(UIDragHandler handler)
        {
            if (!Desktop.Active || dragging == null || dragging != handler.transform || !SecondScreenApi.RegisteredCustom(dragging))
                return false;
            Desktop.SamplePointer();
            if (!Desktop.OnPanelDisplay() || (Desktop.PointerDisplay == 1 && InputGuard.SecondaryBlocked())) return true;
            if (Desktop.IsSecondary(dragging) != (Desktop.PointerDisplay == 1)) SecondScreenApi.ToggleCustom(dragging);
            var p = Desktop.Pointer - dragging.TransformVector(grabPoint);
            dragging.position = new Vector3(Mathf.Round(p.x), Mathf.Round(p.y), dragging.position.z);
            return true;
        }

        [HarmonyPatch(typeof(UIDragHandler), nameof(UIDragHandler.OnDrag))]
        private static class Move
        {
            private static bool Prefix(UIDragHandler __instance, PointerEventData eventData) =>
                eventData.button != PointerEventData.InputButton.Left || !Position(__instance);
        }

        [HarmonyPatch(typeof(UIDragHandler), nameof(UIDragHandler.OnEndDrag))]
        private static class End
        {
            private static void Prefix(UIDragHandler __instance, PointerEventData eventData)
            {
                if (eventData.button != PointerEventData.InputButton.Left || dragging != __instance.transform) return;
                if (Position(__instance)) SecondScreenApi.FitWindow(dragging);
                dragging = null;
            }
        }
    }
}
