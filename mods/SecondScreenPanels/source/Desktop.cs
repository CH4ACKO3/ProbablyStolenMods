using ProbablyStolenMods;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace SecondScreen
{
    public sealed class Mod : IMod
    {
        private Desktop desktop;
        public void Init(ModManifest manifest) => ScreenShortcut.Init();
        public void OnEnable()
        {
            ModHook.OnGameLoadedLate += ShopLayout.Loaded;
            desktop = new GameObject("Second Screen Prototype").AddComponent<Desktop>();
            ViewDisplayServices.Enable();
            ScreenShortcut.AddOptions();
            Object.DontDestroyOnLoad(desktop.gameObject);
        }
        public void OnDisable()
        {
            ModHook.OnGameLoadedLate -= ShopLayout.Loaded;
            ViewDisplayServices.Disable();
            ModHelper.RemoveGameOptions(ContentScreen.ModId);
            if (desktop != null) { Desktop.Close(); Object.Destroy(desktop.gameObject); }
            ShopLayout.Reset();
            AppraisalDisplay.Disable();
            SecondScreenApi.Disable();
        }
    }

    public sealed class Desktop : MonoBehaviour
    {
        private sealed class Home
        {
            public Transform Parent;
            public Vector2 Position;
        }

        private static readonly Dictionary<PixelWindow, Home> windows = new Dictionary<PixelWindow, Home>();
        private static readonly List<RaycastResult> hits = new List<RaycastResult>();
        private static readonly Dictionary<PixelWindow, Vector2> parked = new Dictionary<PixelWindow, Vector2>();
        private static GameObject surface;
        private static Camera clearCamera;
        internal static int OutputIndex { get; private set; } = 1;
        // Saved layouts and mod services use 0 for main and 1 for the selected screen.
        internal static int LogicalDisplay(int index) => index == 0 ? 0 : index == OutputIndex ? 1 : 2;
        private string selectedOutput;
        private float nextLayoutCheck;
        private static bool outputChanged;
        private static int? surfaceScene;
        private static Canvas canvas;
        internal static Rect SecondaryPixelRect => canvas.pixelRect;
        private static Sprite shutterTile;
        internal static TreeNodeRender WindowRoot, OverlayRoot;
        internal static bool Active => WindowRoot != null && WindowRoot.gameObject.activeInHierarchy && RenderHandler.current != null;
        private static int pointerFrame = -1;
        private static RectInt? secondaryBounds;
        private bool wanted = true;
        private float nextOpenAttempt;
        private string lastUnavailable;
        internal static Vector3 RawPointer, Pointer;
        internal static int PointerDisplay;

        internal static void SamplePointer()
        {
            if (pointerFrame == Time.frameCount) return;
            pointerFrame = Time.frameCount;
            RawPointer = Input.mousePosition;
            var relative = Active && OutputIndex < Display.displays.Length ? Display.RelativeMouseAt(RawPointer) : Vector3.zero;
            PointerDisplay = LogicalDisplay((int)relative.z);
            Pointer = PointerDisplay == 1 ? new Vector3(relative.x, relative.y, 0) : RawPointer;
            if (PointerDisplay == 1)
            {
                // Raw and local coordinates refer to the same pixel, with Y increasing upwards.
                var display = Display.displays[OutputIndex];
                var bounds = new RectInt(Mathf.RoundToInt(RawPointer.x - Pointer.x),
                    Screen.height - display.systemHeight - Mathf.RoundToInt(RawPointer.y - Pointer.y),
                    display.systemWidth, display.systemHeight);
                if (!secondaryBounds.HasValue || !secondaryBounds.Value.Equals(bounds))
                {
                    secondaryBounds = bounds;
                    Debug.Log($"[SecondScreen] Secondary bounds relative to main top-left (Unity pixels): {bounds}");
                }
            }
        }

        internal static string Side(int index)
        {
            for (int y = 0; y < Screen.height; y += Mathf.Max(1, Screen.height / 8))
            {
                if (Display.RelativeMouseAt(new Vector3(-1, y)).z == index) return "display_left";
                if (Display.RelativeMouseAt(new Vector3(Screen.width + 1, y)).z == index) return "display_right";
            }
            for (int x = 0; x < Screen.width; x += Mathf.Max(1, Screen.width / 8))
            {
                if (Display.RelativeMouseAt(new Vector3(x, -1)).z == index) return "display_below";
                if (Display.RelativeMouseAt(new Vector3(x, Screen.height + 1)).z == index) return "display_above";
            }
            return null;
        }

        internal static bool SecondaryOnLeft() => secondaryBounds.HasValue
            ? secondaryBounds.Value.center.x < Screen.width * .5f : Side(OutputIndex) == "display_left";

        public static Vector3 MousePosition()
        {
            if (!Active) return Input.mousePosition;
            SamplePointer();
            return Pointer;
        }

        private void Update()
        {
            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (ctrl && shift && Input.GetKeyDown(KeyCode.F10)) { wanted = false; Close(); return; }
            if (surface != null && (!RenderReady() || WindowRoot == null)) Close();
            if (surface != null && !OutputAvailable())
            {
                Close();
                ShopLayout.Loaded();
            }
            if (surface != null) SyncStoreView();
            bool toggle = ScreenShortcut.Pressed(ctrl, shift);
            bool move = ctrl && !shift && Input.GetKeyDown(KeyCode.F9);
            if ((toggle || move) && !InputGuard.SecondaryBlocked() && !ShopInput.Busy())
            {
                if (toggle)
                {
                    // A failed activation can be retried without turning off auto-open.
                    wanted = surface == null;
                    if (!wanted) Close();
                    else TryOpen(showStatus: true);
                }
                else if (Active) { SamplePointer(); MoveHoveredWindow(); }
            }
            if (wanted && surface == null && Time.unscaledTime >= nextOpenAttempt && !ShopInput.Busy())
                TryOpen(showStatus: false);
        }

        private void TryOpen(bool showStatus)
        {
            nextOpenAttempt = Time.unscaledTime + 1f;
            if (!RenderReady() || EmporiumEntry.Instance?.storePhysical == null || PlayerStore.Instance == null) return;

            string issue = DisplayIssue();
            if (issue == null) issue = SelectOutput();
            if (issue == null)
            {
                CreateSurface();
                AppraisalDisplay.Enable();
                Debug.Log($"[SecondScreen] Enabled on output {OutputIndex}.");
                lastUnavailable = null;
                return;
            }
            if (lastUnavailable != issue || showStatus)
            {
                Debug.LogWarning($"[SecondScreen] {issue}: {Display.displays.Length} display(s), " +
                    $"{Screen.fullScreenMode} {Screen.width}x{Screen.height} at {Screen.mainWindowPosition}, " +
                    $"main display {Display.main.systemWidth}x{Display.main.systemHeight}.");
                lastUnavailable = issue;
            }
            if (showStatus)
                StoreUIManager.Instance?.Notify(ModHelper.GetLocalized(ContentScreen.ModId, issue));
        }

        // Transitions can finish after Update; hide before the next rendered frame.
        private void LateUpdate()
        {
            if (Active && !ShopInput.InStoreView()) Suspend();
            bool resized = Active && UpdatePanelScale();
            ShopLayout.Restore();
            ModHelper.Lookup<System.Action>(ViewDisplayServices.ViewsId, "restore")?.Invoke();
            SecondScreenApi.Refresh(resized);
        }

        private static void SyncStoreView()
        {
            if (!ShopInput.InStoreView()) { Suspend(); return; }
            if (Active) return;
            SetPanelsActive(true);
            pointerFrame = -1;
            foreach (var entry in parked)
            {
                var window = entry.Key;
                if (window.handler == null || !window.IsVisible()) continue;
                ChangeDisplay(window);
                window.rectTransform.anchoredPosition = entry.Value;
                window.FixBounds();
            }
            parked.Clear();
        }

        internal static void Suspend()
        {
            if (!Active) return;
            ShopLayout.Capture();
            foreach (var entry in windows)
                if (entry.Key.handler != null) parked[entry.Key] = entry.Key.rectTransform.anchoredPosition;
            ReturnContent();
            SetPanelsActive(false);
            pointerFrame = -1;
        }

        private static void SetPanelsActive(bool active)
        {
            WindowRoot.gameObject.SetActive(active);
            OverlayRoot.gameObject.SetActive(active);
        }

        private static bool RenderReady() => RenderHandler.current != null && RenderHandler.current.windowRoot != null &&
            RenderHandler.current.windowUICanvas != null;

        private static string DisplayIssue()
        {
            if (Display.displays.Length < 2) return "display_missing";
            var mode = Screen.fullScreenMode;
            if ((mode != FullScreenMode.FullScreenWindow &&
                !(mode == FullScreenMode.Windowed && Screen.mainWindowPosition == Vector2Int.zero)) ||
                Screen.width != Display.main.systemWidth || Screen.height != Display.main.systemHeight)
                return "display_mode";
            return null;
        }

        private bool OutputAvailable()
        {
            if (DisplayIssue() != null) return false;
            if (OutputIndex < Display.displays.Length && Display.displays[OutputIndex].active)
            {
                if (selectedOutput == ScreenShortcut.Output && Time.unscaledTime < nextLayoutCheck) return true;
                if (ShopInput.Busy()) return true;
            }
            return SelectOutput() == null;
        }

        private string SelectOutput()
        {
            int index = DisplayChoice.Resolve();
            if (index < 1) return "display_mapping";
            var display = Display.displays[index];
            if (!display.active) display.Activate();
            if (!display.active) return "display_activation_failed";
            selectedOutput = ScreenShortcut.Output;
            nextLayoutCheck = Time.unscaledTime + 2f;
            if (OutputIndex != index)
            {
                OutputIndex = index;
                secondaryBounds = null;
                pointerFrame = -1;
                if (surface != null)
                {
                    canvas.targetDisplay = index;
                    clearCamera.targetDisplay = index;
                    outputChanged = true;
                }
            }
            return null;
        }

        private static float PanelScale()
        {
            var secondary = Display.displays[OutputIndex];
            // Use the same logical UI resolution, while drawing each canvas at its own native resolution.
            float ratio = Mathf.Min((float)secondary.renderingWidth / Screen.width,
                                    (float)secondary.renderingHeight / Screen.height);
            return RenderHandler.current.windowUICanvas.scaleFactor * (ratio > 0 ? ratio : 1f) * ScreenShortcut.PanelScale;
        }

        private static bool UpdatePanelScale()
        {
            float scale = PanelScale();
            if (!outputChanged && Mathf.Approximately(canvas.scaleFactor, scale)) return false;
            outputChanged = false;
            canvas.scaleFactor = scale;
            Canvas.ForceUpdateCanvases();
            var bounds = WindowRoot.rectTransform.rect.size;
            foreach (var window in windows.Keys)
            {
                if (window.handler == null || !window.IsVisible()) continue;
                var rect = window.rectTransform;
                var pos = rect.anchoredPosition;
                var size = Vector2.Scale(new Vector2(window.widthPixels, window.heightPixels), rect.localScale);
                // Native PixelWindow roots have no rect of their own. Keep the title reachable without resizing the window.
                rect.anchoredPosition = new Vector2(Mathf.Clamp(pos.x, 0, Mathf.Max(0, bounds.x - size.x)),
                    Mathf.Clamp(pos.y, Mathf.Min(0, size.y - bounds.y), 0));
            }
            return true;
        }

        internal static bool OnPanelDisplay()
        {
            if (PointerDisplay == 1)
                return canvas.pixelRect.Contains(Pointer);
            return PointerDisplay == 0 && Pointer.x >= 0 && Pointer.y >= 0 &&
                Pointer.x < Screen.width && Pointer.y < Screen.height;
        }

        private static void CreateSurface()
        {
            windows.Clear();
            ItemMultiSelectHandler.current?.Cancel();
            surface = new GameObject("Second Screen Surface", typeof(RectTransform));
            surfaceScene = surface.scene.handle;
            canvas = surface.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.targetDisplay = OutputIndex;
            canvas.sortingOrder = 10;
            canvas.scaleFactor = PanelScale();
            surface.AddComponent<GraphicRaycaster>();
            if (clearCamera == null)
            {
                var cameraObject = new GameObject("Second Screen Clear");
                Object.DontDestroyOnLoad(cameraObject);
                clearCamera = cameraObject.AddComponent<Camera>();
                clearCamera.cullingMask = 0;
                clearCamera.clearFlags = CameraClearFlags.SolidColor;
                clearCamera.depth = -100;
            }
            clearCamera.targetDisplay = OutputIndex;
            clearCamera.enabled = true;
            clearCamera.backgroundColor = new Color(0.07f, 0.08f, 0.09f);
            AddShutterBackground();
            WindowRoot = CreateRoot("Containers");
            OverlayRoot = CreateRoot("Drag and Tooltip");
            SetPanelsActive(ShopInput.InStoreView());
            Canvas.ForceUpdateCanvases();
            pointerFrame = -1;
        }

        private static void AddShutterBackground()
        {
            var shutter = StoreShutterButton.Instance?.shutterGameObject;
            var sprite = shutter != null ? shutter.GetComponent<SpriteRenderer>()?.sprite : null;
            if (sprite == null || sprite.name != "shutter_door" || sprite.packed ||
                sprite.rect.width != 960 || sprite.rect.height != 540) return;

            // Inside the vanilla door: 18 full slats, excluding the transparent surround and side rails.
            var tileRect = new Rect(sprite.rect.x + 333, sprite.rect.y + 288, 294, 216);
            shutterTile = Sprite.Create(sprite.texture, tileRect, Vector2.zero, sprite.pixelsPerUnit, 0, SpriteMeshType.FullRect);
            var image = new GameObject("Shutter Background", typeof(RectTransform)).AddComponent<Image>();
            image.rectTransform.SetParent(canvas.transform, false);
            image.rectTransform.SetAsFirstSibling();
            image.rectTransform.anchorMin = Vector2.zero;
            image.rectTransform.anchorMax = Vector2.one;
            image.rectTransform.offsetMin = image.rectTransform.offsetMax = Vector2.zero;
            image.raycastTarget = false;
            image.sprite = shutterTile;
            image.type = Image.Type.Tiled;
        }

        private static TreeNodeRender CreateRoot(string name)
        {
            var root = TreeNodeRender.InstantiateAsRoot(surface.transform);
            root.name = name;
            root.image.enabled = false;
            root.image.raycastTarget = false;
            root.mask.enabled = false;
            root.rectTransform.anchorMin = Vector2.zero;
            root.rectTransform.anchorMax = Vector2.one;
            root.rectTransform.offsetMin = root.rectTransform.offsetMax = Vector2.zero;
            root.rectTransform.pivot = new Vector2(0, 1);
            return root;
        }

        private static void MoveHoveredWindow()
        {
            if (EventSystem.current == null) return;
            hits.Clear();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = RawPointer }, hits);
            if (hits.Count == 0) return;
            for (var t = hits[0].gameObject.transform; t != null; t = t.parent)
            {
                if (SecondScreenApi.ToggleCustom(t as RectTransform)) return;
                var node = t.GetComponent<TreeNodeRender>();
                if (node == null || node.window == null) continue;
                var window = node.window;
                if (!window.canMove || (window.parentItems.Count == 0 && !SecondScreenApi.Registered(window.rectTransform))) return;
                Toggle(window);
                return;
            }
        }

        internal static bool Contains(PixelWindow window) => window != null && windows.ContainsKey(window);
        internal static bool IsSecondary(Transform t) => Active && t != null && t.IsChildOf(surface.transform);

        internal static void LocalizePointer(Transform target, ref Vector2 point)
        {
            if (!Active) return;
            SamplePointer();
            if (PointerDisplay == 1 && point.Equals((Vector2)RawPointer) && IsSecondary(target))
                point = Pointer;
        }

        internal static void FollowItem(GameItem item, PixelWindow window, ref Vector2 mousePosition)
        {
            if (!Active || !(item is GameItemElement source) || source.handler == null ||
                window?.handler == null || window.isLocked || window.IsVisible()) return;
            if (!SecondScreenApi.Registered(window.rectTransform))
            {
                int saved = -1;
                if (window == item.contentWindow && PlayerStore.Instance != null)
                {
                    saved = ModHelper.Lookup<System.Func<GameItem, int?>>(ViewDisplayServices.ViewsId, "preferred-display")?.Invoke(item) ?? ContentScreen.Read(item);
                }
                bool followSource = saved < 0 || item != DraggedContainerWindows.Reopening;
                SetNativeDisplay(window, saved == 1 || (followSource && IsSecondary(source.handler.transform)));
            }
            LocalizePointer(window.rectTransform, ref mousePosition);
        }

        internal static void Toggle(PixelWindow window)
        {
            ChangeDisplay(window);
            SecondScreenApi.PlayerMoved(window.rectTransform, Contains(window));
            if (!Contains(window)) return;
            window.rectTransform.anchoredPosition = new Vector2(24 + (windows.Count - 1) * 24, -24 - (windows.Count - 1) * 24);
            window.FixBounds();
            window.ToFront();
        }

        internal static void SetNativeDisplay(PixelWindow window, bool secondary)
        {
            if (Contains(window) == secondary) return;
            ChangeDisplay(window);
            if (secondary) window.FixBounds();
        }

        internal static void ReturnRegistered(PixelWindow window)
        {
            parked.Remove(window);
            if (Contains(window)) ChangeDisplay(window);
        }

        private static void ChangeDisplay(PixelWindow window)
        {
            if (windows.TryGetValue(window, out var home))
            {
                Restore(window, home);
                windows.Remove(window);
                return;
            }
            windows.Add(window, new Home { Parent = window.rectTransform.parent, Position = window.rectTransform.anchoredPosition });
            window.rectTransform.SetParent(WindowRoot.rectTransform, false);
        }

        internal static void Forget(PixelWindow window) { windows.Remove(window); parked.Remove(window); }

        private static void Restore(PixelWindow window, Home home)
        {
            if (window.handler == null) return;
            var parent = home.Parent != null ? home.Parent : RenderHandler.current?.windowRoot?.transform;
            if (parent == null) return;
            window.rectTransform.SetParent(parent, false);
            window.rectTransform.anchoredPosition = home.Position;
            window.FixBounds();
        }

        internal static void PositionGhost()
        {
            if (!Active || !(ItemMouseDragHandler.current?.GetCurrentItem() is GameItemElement item) ||
                !ItemMouseDragHandler.current.IsDraggingItem || item.IsDestroyed()) return;
            SamplePointer();
            var parent = PointerDisplay == 1 ? OverlayRoot : RenderHandler.current.overlayRoot;
            if (item.fakeMiddle.parent != parent) item.fakeMiddle.SetParent(parent, false);
            var local = parent.rectTransform.InverseTransformPoint(Pointer);
            item.SetCenteredPosition(local.x, local.y);
        }

        private static void ReturnContent()
        {
            CustomTooltipDisplay.Close();
            DraggedContainerWindows.Clear();
            EquippedToolCursor.Return();
            WindowDrag.Finish();
            ItemMouseDragHandler.current?.Cancel();
            ItemMultiSelectHandler.current?.Cancel();
            GroupSelection.ReturnBand();
            PopupDisplay.ReturnWindows();
            SecondScreenApi.ReturnCustomWindows();
            foreach (var entry in windows) Restore(entry.Key, entry.Value);
            windows.Clear();
        }

        internal static void Close()
        {
            if (WindowRoot != null && WindowRoot.gameObject.scene.isLoaded) ShopLayout.Capture();
            parked.Clear();
            if (clearCamera != null) clearCamera.enabled = false;
            surfaceScene = null;
            if (surface == null)
            {
                windows.Clear();
                GroupSelection.ReturnBand();
                PopupDisplay.ReturnWindows();
                SecondScreenApi.ReturnCustomWindows();
                return;
            }
            if (WindowRoot != null && WindowRoot.gameObject.activeSelf) ReturnContent();
            surface.SetActive(false);
            Object.Destroy(surface);
            if (shutterTile != null) Object.Destroy(shutterTile);
            shutterTile = null;
            surface = null;
            WindowRoot = OverlayRoot = null;
            secondaryBounds = null;
            pointerFrame = -1;
            Debug.Log("[SecondScreen] Panels returned. Unity releases the secondary display when the game exits.");
        }

        private void OnEnable() => SceneManager.sceneUnloaded += SceneUnloaded;
        private void OnDisable() => SceneManager.sceneUnloaded -= SceneUnloaded;

        private static void SceneUnloaded(Scene scene)
        {
            if (surfaceScene == scene.handle) { ShopLayout.Reset(); Close(); }
        }

        private void OnDestroy()
        {
            Close();
            if (clearCamera != null) Object.Destroy(clearCamera.gameObject);
            clearCamera = null;
        }
    }
}
