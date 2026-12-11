using HarmonyLib;
using UnityEngine;

namespace SecondScreen
{
    [HarmonyPatch(typeof(CustomUIManager), "PositionTooltip")]
    internal static class CustomTooltipDisplay
    {
        private static RectTransform moved;
        private static Transform home;
        private static Vector3 homeScale;

        private static bool Prefix(GameObject ___tooltipInstance, CustomUITooltipTrigger ___tooltipOwner)
        {
            if (!Desktop.IsSecondary(___tooltipOwner != null ? ___tooltipOwner.transform : null) ||
                !(___tooltipInstance?.transform is RectTransform rect))
            {
                Restore();
                return true;
            }
            Desktop.SamplePointer();
            if (Desktop.PointerDisplay != 1)
            {
                Restore();
                CustomUIManager.Instance?.HideTooltip(___tooltipOwner);
                return false;
            }
            var root = Desktop.OverlayRoot.rectTransform;
            if (rect.parent != root)
            {
                moved = rect;
                home = rect.parent;
                homeScale = rect.localScale;
                float ratio = rect.lossyScale.x / RenderHandler.current.windowUICanvas.scaleFactor;
                rect.SetParent(root, false);
                rect.localScale = Vector3.one * ratio;
                rect.SetAsLastSibling();
            }

            var bounds = Desktop.SecondaryPixelRect;
            var size = Vector2.Scale(rect.rect.size, rect.lossyScale);
            var cursor = Desktop.Pointer + new Vector3(12, -12);
            rect.position = new Vector3(Mathf.Clamp(cursor.x, bounds.xMin, Mathf.Max(bounds.xMin, bounds.xMax - size.x)),
                Mathf.Clamp(cursor.y, Mathf.Min(bounds.yMax, bounds.yMin + size.y), bounds.yMax), rect.position.z);
            return false;
        }

        internal static void Close()
        {
            if (moved == null) return;
            CustomUIManager.Instance?.HideTooltip(null);
            Restore();
        }

        private static void Restore()
        {
            if (moved != null && home != null && Desktop.OverlayRoot != null && moved.parent == Desktop.OverlayRoot.rectTransform)
            {
                moved.SetParent(home, false);
                moved.localScale = homeScale;
            }
            moved = null;
            home = null;
        }
    }
}
