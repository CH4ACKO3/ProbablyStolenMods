using System;
using UnityEngine;

namespace WindowViews
{
    public sealed class Mod : IMod
    {
        internal const string Id = "ch4acko3_window_views";
        private GameObject root;
        public void Init(ModManifest manifest) => ViewPicker.Configure();
        public void OnEnable()
        {
            ViewPicker.AddOptions();
            root = new GameObject("Window Views");
            root.AddComponent<ViewPicker>();
            UnityEngine.Object.DontDestroyOnLoad(root);
            ModHook.OnGameLoadedLate += PanelViews.Loaded;
            PanelViews.Loaded();
            ModHelper.Expose(Id, "claims-wheel", (Func<bool>)ViewPicker.ClaimsWheel);
            ModHelper.Expose(Id, "restore", (Action)PanelViews.RestoreLoaded);
            ModHelper.Expose(Id, "end-preview", (Action)PanelViews.EndPreview);
            ModHelper.Expose(Id, "before-container-drag", (Action)PanelViews.BeforeContainerDrag);
            ModHelper.Expose(Id, "preferred-display", (Func<GameItem, int?>)PreferredDisplay);
        }
        private static int? PreferredDisplay(GameItem item)
        {
            if (!PanelViews.UsesViewPosition(item)) return null;
            var place = PanelViews.Position(item);
            return place == null ? -1 : place.secondary ? 1 : 0;
        }
        public void OnDisable()
        {
            ModHelper.RemoveGameOptions(Id);
            ModHook.OnGameLoadedLate -= PanelViews.Loaded;
            foreach (var name in new[] { "claims-wheel", "restore", "end-preview", "before-container-drag", "preferred-display" })
                ModHelper.Expose(Id, name, null);
            if (root != null) { root.SetActive(false); UnityEngine.Object.Destroy(root); }
            PanelViews.SaveCurrent();
            PanelViews.Reset();
            ViewDrag.Clear();
        }
    }
}
