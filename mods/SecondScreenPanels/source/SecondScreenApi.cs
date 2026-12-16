using System.Collections.Generic;
using UnityEngine;

namespace SecondScreen
{
    public enum WindowPlacement { PreferSecondary, FollowSource }

    // All entry points use the Unity main thread. Register the window after creating its root.
    public static class SecondScreenApi
    {
        public static int ApiVersion => 1;
        public static bool IsAvailable => Desktop.Active;

        public static int GetDisplay(Transform element)
        {
            var canvas = element != null ? element.GetComponentInParent<Canvas>(true) : null;
            return canvas != null ? Desktop.LogicalDisplay(canvas.rootCanvas.targetDisplay) : -1;
        }

        public static bool Register(PixelWindow window, WindowPlacement placement, Transform source = null) =>
            window?.handler != null && Bind(window.rectTransform, window, null, placement, source);

        public static bool Register(CustomUIWindow window, WindowPlacement placement, Transform source = null) =>
            window != null && window.IsAlive && Bind(window.Rect, null, window, placement, source);

        public static void Unregister(PixelWindow window)
        {
            if (window?.handler != null) Remove(window.rectTransform);
        }

        public static void Unregister(CustomUIWindow window)
        {
            if (window != null && window.IsAlive) Remove(window.Rect);
        }

        private sealed class Binding
        {
            internal RectTransform Rect, Home, Layer;
            internal int Sibling;
            internal PixelWindow Native;
            internal CustomUIWindow Custom;
            internal WindowPlacement Placement;
            internal Transform Source;
            internal bool? Manual;
            internal bool Alive => Rect != null && (Custom == null || Custom.IsAlive);
        }

        private static readonly Dictionary<RectTransform, Binding> bindings = new Dictionary<RectTransform, Binding>();
        private static bool returning;
        private static readonly Vector3[] corners = new Vector3[4];
        private static readonly List<Binding> snapshot = new List<Binding>();
        private static readonly Dictionary<RectTransform, RectTransform> layers = new Dictionary<RectTransform, RectTransform>();

        private static bool Bind(RectTransform rect, PixelWindow native, CustomUIWindow custom, WindowPlacement placement, Transform source)
        {
            if (rect == null || !(rect.parent is RectTransform) || rect.GetComponentInParent<Canvas>(true) == null ||
                (placement != WindowPlacement.PreferSecondary && placement != WindowPlacement.FollowSource) ||
                (placement == WindowPlacement.FollowSource && (source == null || source.IsChildOf(rect)))) return false;
            if (placement == WindowPlacement.PreferSecondary) source = null;
            if (!bindings.TryGetValue(rect, out var b))
                bindings.Add(rect, b = new Binding { Rect = rect, Native = native, Custom = custom });
            if (b.Placement != placement || b.Source != source) b.Manual = null;
            b.Placement = placement;
            b.Source = source;
            Sync(b);
            return true;
        }

        internal static bool Registered(RectTransform rect) => rect != null && bindings.ContainsKey(rect);

        internal static void FollowPanel(RectTransform rect, Transform source)
        {
            Remove(rect);
            if (source != null) Bind(rect, null, null, WindowPlacement.FollowSource, source);
        }

        internal static bool RegisteredCustom(RectTransform rect) =>
            rect != null && bindings.TryGetValue(rect, out var b) && b.Native == null;

        internal static void PlayerMoved(RectTransform rect, bool secondary)
        {
            if (bindings.TryGetValue(rect, out var b)) b.Manual = secondary;
        }

        internal static bool ToggleCustom(RectTransform rect)
        {
            if (rect == null || !bindings.TryGetValue(rect, out var b) || b.Native != null || !Desktop.Active) return false;
            bool secondary = !Desktop.IsSecondary(rect);
            PlayerMoved(rect, secondary);
            SetCustomDisplay(b, secondary);
            return true;
        }

        internal static void Refresh(bool resized)
        {
            if (bindings.Count == 0) return;
            snapshot.AddRange(bindings.Values);
            try
            {
                foreach (var b in snapshot)
                {
                    if (!b.Alive) Remove(b.Rect);
                    else if (bindings.TryGetValue(b.Rect, out var current) && current == b)
                    {
                        Sync(b);
                        if (resized && b.Layer != null && b.Rect.gameObject.activeInHierarchy) FitWindow(b.Rect);
                    }
                }
            }
            finally { snapshot.Clear(); }
        }

        internal static void CaptureLayout(List<ShopLayout.Extension> entries)
        {
            foreach (var b in bindings.Values)
                if (b.Custom != null && b.Custom.IsVisible && !string.IsNullOrEmpty(b.Custom.id) && Desktop.IsSecondary(b.Rect))
                    entries.Add(new ShopLayout.Extension { layer = b.Custom.layerId, id = b.Custom.id,
                        position = b.Rect.anchoredPosition, moved = b.Manual == true });
        }

        private static void Sync(Binding b)
        {
            if (!Desktop.Active || returning) return;
            if (b.Layer != null && b.Home == null)
            {
                // The game can recreate a CustomUI layer while its window is on the other canvas.
                SetCustomDisplay(b, false);
                return;
            }
            ShopLayout.Extension saved = null;
            if (b.Custom != null && b.Custom.IsVisible && ShopLayout.Take(b.Custom, out saved) && saved.moved)
                b.Manual = true;
            bool secondary = b.Manual ?? (b.Placement == WindowPlacement.PreferSecondary || Desktop.IsSecondary(b.Source));
            if (b.Native != null) Desktop.SetNativeDisplay(b.Native, secondary);
            else SetCustomDisplay(b, secondary);
            if (saved != null && secondary)
            {
                b.Rect.anchoredPosition = saved.position;
                FitWindow(b.Rect);
            }
        }

        private static void SetCustomDisplay(Binding b, bool secondary)
        {
            if (!secondary)
            {
                var layer = b.Layer;
                if (layer == null) return;
                b.Layer = null;
                if (b.Rect != null)
                {
                    var home = b.Home;
                    if (home == null && b.Custom != null) home = CustomUIManager.Instance?.GetLayerRoot(b.Custom.layerId);
                    if (home != null)
                    {
                        b.Rect.SetParent(home, false);
                        if (home == b.Home) b.Rect.SetSiblingIndex(b.Sibling);
                    }
                }
                if (layers.TryGetValue(b.Home, out var owned) && owned == layer && layer.childCount == 0)
                {
                    layers.Remove(b.Home);
                    UnityEngine.Object.Destroy(layer.gameObject);
                }
                b.Home = null;
                return;
            }

            if (b.Home == null)
            {
                CustomWindowDrag.Prepare(b.Rect);
                b.Home = b.Rect.parent as RectTransform;
                if (b.Home == null) return;
                b.Sibling = b.Rect.GetSiblingIndex();
            }
            if (!layers.TryGetValue(b.Home, out var parent) || parent == null)
            {
                parent = (RectTransform)new GameObject("Extension windows", typeof(RectTransform)).transform;
                layers[b.Home] = parent;
                parent.SetParent(Desktop.OverlayRoot.rectTransform, false);
                parent.SetAsFirstSibling();
            }
            // CustomUI and native inventory windows use different logical resolutions.
            var root = Desktop.OverlayRoot.rectTransform;
            float scale = b.Home.lossyScale.x / RenderHandler.current.windowUICanvas.scaleFactor;
            if (scale <= 0) return;
            if (parent.pivot != b.Home.pivot || parent.anchorMin != b.Home.pivot || parent.anchorMax != b.Home.pivot)
                parent.anchorMin = parent.anchorMax = parent.pivot = b.Home.pivot;
            var size = root.rect.size / scale;
            if (parent.sizeDelta != size) parent.sizeDelta = size;
            if (!Mathf.Approximately(parent.localScale.x, scale)) parent.localScale = new Vector3(scale, scale, 1);
            b.Layer = parent;
            if (b.Rect.parent != parent)
            {
                b.Rect.SetParent(parent, false);
                FitWindow(b.Rect);
            }
        }

        internal static void FitWindow(RectTransform rect)
        {
            if (!(rect.parent is RectTransform parent)) return;
            rect.GetWorldCorners(corners);
            Vector2 min = parent.InverseTransformPoint(corners[0]), max = min;
            for (int i = 1; i < corners.Length; i++)
            {
                Vector2 p = parent.InverseTransformPoint(corners[i]);
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }
            var bounds = parent.rect;
            // Keep the top-left (including the title) reachable for oversize panels.
            float x = Mathf.Clamp(min.x, bounds.xMin, Mathf.Max(bounds.xMin, bounds.xMax - (max.x - min.x)));
            float y = Mathf.Clamp(max.y, Mathf.Min(bounds.yMax, bounds.yMin + (max.y - min.y)), bounds.yMax);
            rect.anchoredPosition += new Vector2(x - min.x, y - max.y);
        }

        internal static void Remove(RectTransform rect)
        {
            if (ReferenceEquals(rect, null) || !bindings.TryGetValue(rect, out var b)) return;
            bindings.Remove(rect);
            if (b.Native != null) Desktop.ReturnRegistered(b.Native);
            else SetCustomDisplay(b, false);
        }

        internal static void ReturnCustomWindows()
        {
            returning = true;
            try
            {
                foreach (var b in new List<Binding>(bindings.Values))
                    if (b.Native == null) SetCustomDisplay(b, false);
                foreach (var layer in layers.Values)
                    if (layer != null) UnityEngine.Object.Destroy(layer.gameObject);
                layers.Clear();
            }
            finally { returning = false; }
        }

        internal static void Disable()
        {
            bindings.Clear();
        }
    }
}
