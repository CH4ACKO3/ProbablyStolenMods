using System;
using UnityEngine;

namespace WindowViews
{
    internal static class DisplayLink
    {
        internal const string ScreenId = "ch4acko3_second_screen_prototype";
        private static T Service<T>(string key) where T : Delegate => ModHelper.Lookup<T>(ScreenId, key);
        internal static bool HasHost => Service<Func<bool>>("display-active") != null;
        internal static bool Active => Service<Func<bool>>("display-active")?.Invoke() == true;
        internal static bool SecondaryOnLeft() => Service<Func<bool>>("secondary-left")?.Invoke() == true;
        internal static Canvas SecondaryCanvas => Service<Func<Canvas>>("secondary-canvas")?.Invoke();
        internal static Vector3 Pointer { get; private set; }
        internal static int PointerDisplay { get; private set; }
        internal static void SamplePointer()
        {
            var position = Active ? Service<Func<Vector3>>("display-pointer")?.Invoke() : null;
            PointerDisplay = (int)(position?.z ?? 0);
            Pointer = position is Vector3 p ? new Vector3(p.x, p.y, 0) : Input.mousePosition;
        }
        internal static bool Contains(PixelWindow w) => Service<Func<PixelWindow, bool>>("on-secondary")?.Invoke(w) == true;
        internal static void SetNativeDisplay(PixelWindow w, bool secondary) => Service<Action<PixelWindow, bool>>("set-display")?.Invoke(w, secondary);
        internal static bool Registered(RectTransform rect) => Service<Func<RectTransform, bool>>("registered")?.Invoke(rect) == true;
        internal static bool Register(CustomUIWindow w) => Service<Func<CustomUIWindow, bool>>("register-secondary")?.Invoke(w) == true;
        internal static void Unregister(CustomUIWindow w) => Service<Action<CustomUIWindow>>("unregister")?.Invoke(w);
        internal static bool TemporarilyClosed(int id) => Service<Func<int, bool>>("dragged-closed")?.Invoke(id) == true;
        internal static void ClearDragged() => Service<Action>("clear-dragged")?.Invoke();
    }
}
