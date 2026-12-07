using System;
using UnityEngine;

namespace SecondScreen
{
    internal static class ViewDisplayServices
    {
        internal const string ViewsId = "ch4acko3_window_views";
        private static void Offer(string name, Delegate service) => ModHelper.Expose(ContentScreen.ModId, name, service);
        internal static void Enable()
        {
            Offer("display-active", (Func<bool>)(() => Desktop.Active));
            Offer("display-pointer", (Func<Vector3>)(() => {
                Desktop.SamplePointer();
                return new Vector3(Desktop.Pointer.x, Desktop.Pointer.y, Desktop.PointerDisplay);
            }));
            Offer("secondary-left", (Func<bool>)Desktop.SecondaryOnLeft);
            Offer("secondary-canvas", (Func<Canvas>)(() => Desktop.WindowRoot?.GetComponentInParent<Canvas>()?.rootCanvas));
            Offer("on-secondary", (Func<PixelWindow, bool>)Desktop.Contains);
            Offer("set-display", (Action<PixelWindow, bool>)Desktop.SetNativeDisplay);
            Offer("registered", (Func<RectTransform, bool>)SecondScreenApi.Registered);
            Offer("register-secondary", (Func<CustomUIWindow, bool>)(w => SecondScreenApi.Register(w, WindowPlacement.PreferSecondary)));
            Offer("unregister", (Action<CustomUIWindow>)SecondScreenApi.Unregister);
            Offer("dragged-closed", (Func<int, bool>)DraggedContainerWindows.TemporarilyClosed);
            Offer("clear-dragged", (Action)DraggedContainerWindows.Clear);
        }

        internal static void Disable()
        {
            foreach (var key in new[] { "display-active", "display-pointer", "secondary-left", "secondary-canvas",
                "on-secondary", "set-display", "registered", "register-secondary", "unregister", "dragged-closed", "clear-dragged" })
                Offer(key, null);
        }
    }
}
