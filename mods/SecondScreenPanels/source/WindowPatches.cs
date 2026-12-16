using ProbablyStolenMods;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;

namespace SecondScreen
{
    // Return native windows before the game records its own shop layout for a visit.
    [HarmonyPatch(typeof(EmporiumEntry), nameof(EmporiumEntry.OnLeaveStore))]
    internal static class LeaveStore
    {
        private static void Prefix() => Desktop.Suspend();
    }

    internal static class WindowDrag
    {
        private static readonly System.Reflection.FieldInfo Background = AccessTools.Field(typeof(PixelWindow), "background");
        private static TreeNodeRender handle;
        private static PixelWindow window;
        private static Vector3 grabPoint;

        internal static void Begin(TreeNodeRender node, PointerEventData e, Vector2 desktopPress)
        {
            if (!Desktop.Active || e.pointerId >= 0 || e.button != PointerEventData.InputButton.Left ||
                e.selectedObject == node.gameObject || node.parent == null) return;
            var owner = node.parent.window;
            if (owner == null || !owner.canMove || (owner.parentItems.Count == 0 && !SecondScreenApi.Registered(owner.rectTransform)) || (TreeNodeRender)Background.GetValue(owner) != node) return;
            var press = Display.RelativeMouseAt(desktopPress);
            if ((int)press.z != (Desktop.Contains(owner) ? Desktop.OutputIndex : 0)) return;
            grabPoint = owner.rectTransform.InverseTransformPoint(press.z == 0 ? (Vector3)desktopPress : new Vector3(press.x, press.y));
            window = owner;
            handle = node;
        }

        internal static bool Follow(TreeNodeRender node, PointerEventData e)
        {
            if (!Desktop.Active || node != handle || e.pointerId >= 0 || e.button != PointerEventData.InputButton.Left) return false;
            Desktop.SamplePointer();
            if (!Desktop.OnPanelDisplay() || (Desktop.PointerDisplay == 1 && InputGuard.SecondaryBlocked())) return true;
            if (Desktop.Contains(window) != (Desktop.PointerDisplay == 1)) Desktop.Toggle(window);
            var rect = window.rectTransform;
            // Use the original point in the panel, even when the two canvases have different scales.
            var target = Desktop.Pointer - rect.TransformVector(grabPoint);
            rect.position = new Vector3(Mathf.Round(target.x), Mathf.Round(target.y), rect.position.z);
            return true;
        }

        internal static void Finish()
        {
            if (handle != null && window?.handler != null) window.FixBounds();
            handle = null;
            window = null;
        }

        [HarmonyPatch(typeof(TreeNodeRender), nameof(TreeNodeRender.OnBeginDrag))]
        private static class BeginPatch
        {
            [HarmonyPriority(Priority.First)]
            private static void Prefix(TreeNodeRender __instance, PointerEventData eventData, out Vector2? __state)
            {
                __state = null;
                if (eventData.pointerId >= 0 || eventData.button != PointerEventData.InputButton.Left) return;
                Finish();
                if (!Desktop.Active || !Desktop.IsSecondary(__instance.transform)) return;
                var local = Display.RelativeMouseAt(eventData.pressPosition);
                if (local.z != Desktop.OutputIndex) return;
                __state = eventData.pressPosition;
                eventData.pressPosition = local;
            }

            private static void Postfix(TreeNodeRender __instance, PointerEventData eventData, Vector2? __state, bool __runOriginal)
            {
                // A selection mod can claim the gesture by cancelling the native drag.
                if (__runOriginal) Begin(__instance, eventData, __state ?? eventData.pressPosition);
            }

            private static void Finalizer(PointerEventData eventData, Vector2? __state)
            {
                if (__state.HasValue) eventData.pressPosition = __state.Value;
            }
        }

        [HarmonyPatch(typeof(TreeNodeRender), nameof(TreeNodeRender.OnDrag))]
        private static class MovePatch
        {
            private static bool Prefix(TreeNodeRender __instance, PointerEventData eventData)
            {
                if (!Follow(__instance, eventData)) return true;
                CustomEventHandler.ClearDoubleClickTarget();
                return false;
            }
        }

        [HarmonyPatch(typeof(TreeNodeRender), nameof(TreeNodeRender.OnEndDrag))]
        private static class EndPatch
        {
            private static void Prefix(TreeNodeRender __instance, PointerEventData eventData)
            {
                if (Follow(__instance, eventData)) Finish();
            }
        }
    }

    [HarmonyPatch(typeof(ItemMouseDoubleClickHandler), nameof(ItemMouseDoubleClickHandler.OpenContentAction))]
    internal static class ContentDisplay
    {
        private static void Prefix(GameItem newItem, ref Vector2 mousePosition) =>
            Desktop.FollowItem(newItem, newItem?.contentWindow, ref mousePosition);
    }

    [HarmonyPatch(typeof(GameItem), nameof(GameItem.RememberContentWindowPositionIfMine))]
    internal static class ContentScreen
    {
        internal const string ModId = "ch4acko3_second_screen_prototype";
        private static string Key(GameItem item) => "content-display-" + item.GetUniqueID();

        internal static int Read(GameItem item) => ModHelper.GetModDataInt(ModId, Key(item), -1);

        private static void Postfix(GameItem __instance, PixelWindow window, bool __runOriginal)
        {
            if (__runOriginal && Desktop.Active && PlayerStore.Instance != null && window?.handler != null &&
                window == __instance.contentWindow && window.IsVisible() && !SecondScreenApi.Registered(window.rectTransform))
                ModHelper.SetModDataInt(ModId, Key(__instance), Desktop.Contains(window) ? 1 : 0);
        }
    }

    [HarmonyPatch]
    internal static class ScanOpened
    {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(WaterScannerUIManager), nameof(WaterScannerUIManager.Open));
            yield return AccessTools.Method(typeof(ChemScannerUIManager), nameof(ChemScannerUIManager.Open));
        }

        private static void Postfix(GameObject ___panel, GameItem water)
        {
            if (water is GameItemElement item && ___panel.activeSelf)
                SecondScreenApi.FollowPanel((RectTransform)___panel.transform, item.handler?.transform);
        }
    }

    [HarmonyPatch]
    internal static class ScanClosed
    {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(WaterScannerUIManager), nameof(WaterScannerUIManager.Close));
            yield return AccessTools.Method(typeof(ChemScannerUIManager), nameof(ChemScannerUIManager.Close));
        }
        private static void Postfix(GameObject ___panel) => SecondScreenApi.Remove((RectTransform)___panel.transform);
    }

    [HarmonyPatch(typeof(ItemMouseDoubleClickHandler), nameof(ItemMouseDoubleClickHandler.OpenExamineAction))]
    internal static class ExamineDisplay
    {
        private static void Prefix(GameItem newItem, ref Vector2 mousePosition) =>
            Desktop.FollowItem(newItem, newItem?.examineWindow, ref mousePosition);
    }

    [HarmonyPatch(typeof(PixelWindow), nameof(PixelWindow.Destroy))]
    internal static class DestroyedWindow
    {
        private static void Prefix(PixelWindow __instance) => SecondScreenApi.Unregister(__instance);
        private static void Postfix(PixelWindow __instance) => Desktop.Forget(__instance);
    }

    [HarmonyPatch(typeof(UIFamilyLayer), "Adopt")]
    internal static class KeepSecondaryFamily
    {
        private static bool Prefix(RectTransform windowRect) => !Desktop.IsSecondary(windowRect);
    }

    [HarmonyPatch(typeof(PixelWindow), "EnsureFloatingDock")]
    internal static class KeepSecondaryDock
    {
        private static bool Prefix(PixelWindow __instance) => !Desktop.Contains(__instance);
    }

    [HarmonyPatch(typeof(PixelWindow), nameof(PixelWindow.Show), typeof(Vector2), typeof(Vector2), typeof(bool))]
    internal static class PopupDisplay
    {
        private static readonly HashSet<PixelWindow> moved = new HashSet<PixelWindow>();

        private static PixelWindow menu;
        private static readonly List<RaycastResult> menuHits = new List<RaycastResult>();

        private static bool SecondaryMenuHit(Vector2 position, out GameObject hit, out RichTextElement button)
        {
            hit = null;
            button = null;
            if (!Desktop.Active || menu?.handler == null || !menu.IsVisible() || !Desktop.IsSecondary(menu.rectTransform))
                return false;
            Desktop.SamplePointer();
            if (Desktop.PointerDisplay != 1 || InputGuard.SecondaryBlocked()) return true;
            menuHits.Clear();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = position }, menuHits);
            if (menuHits.Count > 0)
            {
                var top = menuHits[0].gameObject;
                if (top.transform.IsChildOf(menu.rectTransform))
                {
                    hit = top;
                    for (var node = top.GetComponentInParent<TreeNodeRender>(); node != null && node != menu.handler; node = node.parent)
                        if (node.element is RichTextElement text) { button = text; break; }
                }
                else if (top.transform.IsChildOf(Desktop.OverlayRoot.transform)) return true;
            }
            // Native menu rows have logical pixel sizes, even when their RectTransform has zero size.
            Desktop.LocalizePointer(menu.rectTransform, ref position);
            if (button == null && Contains(menu, position) && menu.childElement is GridPixelElement rows)
            {
                hit = menu.handler.gameObject;
                for (int y = 0; y < rows.gridHeight; y++)
                    if (rows.GetElement(0, y) is RichTextElement row && row.handler.gameObject.activeInHierarchy &&
                        Contains(row, position)) { button = row; break; }
            }
            return true;
        }

        private static bool Contains(PixelElement element, Vector2 position)
        {
            var point = element.handler.rectTransform.InverseTransformPoint(position);
            return point.x >= 0 && point.x < element.widthPixels && point.y <= 0 && -point.y < element.heightPixels;
        }

        [HarmonyPatch(typeof(ItemContextHandler), nameof(ItemContextHandler.FindContextMenuNode))]
        private static class MenuHit
        {
            private static bool Prefix(Vector2 eventDataPosition, ref GameObject __result) =>
                !SecondaryMenuHit(eventDataPosition, out __result, out _);
        }

        [HarmonyPatch(typeof(ItemContextHandler), nameof(ItemContextHandler.FindRichTextNode))]
        private static class ButtonHit
        {
            private static bool Prefix(Vector2 eventDataPosition, ref RichTextElement __result) =>
                !SecondaryMenuHit(eventDataPosition, out _, out __result);
        }

        internal static void ReturnWindows()
        {
            if (menu != null && menu.handler != null && Desktop.IsSecondary(menu.rectTransform))
                ItemContextHandler.current?.Stop();
            menu = null;
            foreach (var window in moved)
                if (window.handler != null && RenderHandler.current?.overlayRoot != null)
                {
                    window.Hide();
                    window.handler.SetParent(RenderHandler.current.overlayRoot, false);
                }
            moved.Clear();
        }

        private static void Prefix(PixelWindow __instance, ref Vector2 mousePosition)
        {
            if (!Desktop.Active || (__instance != OverlayHandler.current?.GetTooltipWindow() &&
                !__instance.handler.CompareTag("ContextMenuNode"))) return;
            Desktop.SamplePointer();
            if (__instance.handler.CompareTag("ContextMenuNode")) menu = __instance;
            var root = Desktop.PointerDisplay == 1 ? Desktop.OverlayRoot : RenderHandler.current.overlayRoot;
            if (__instance.handler.parent != root) __instance.handler.SetParent(root, false);
            if (Desktop.PointerDisplay == 1) moved.Add(__instance);
            else moved.Remove(__instance);
            mousePosition = Desktop.Pointer;
        }
    }
}
