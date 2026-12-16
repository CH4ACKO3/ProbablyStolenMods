using ProbablyStolenMods;
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace WindowViews
{
    internal sealed class ViewCardGesture : MonoBehaviour, IPointerDownHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        internal ViewPicker picker;
        internal int index;

        public void OnPointerDown(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Right) picker.BeginName(index);
        }

        public void OnBeginDrag(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left) return;
            e.eligibleForClick = false;
            if (e.pointerPress == gameObject) picker.BeginReorder(index, e.pressPosition);
        }

        public void OnDrag(PointerEventData e) { }
        public void OnEndDrag(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Left) picker.EndReorder(index);
        }
    }

    internal sealed class ViewPicker : MonoBehaviour
    {
        private const int BetweenCards = -2;
        private const int CardWidth = 142, CardHeight = 86;
        private const int Columns = 6, VisibleRows = 4;
        private static ConfigEntry<string> shortcut;
        private static ConfigEntry<bool> toggleShortcut;
        private static string lastBinding;
        private static KeyCode key;
        private static ViewPicker instance;
        private CustomUIWindow popup;
        private DemandHighlights highlights;
        private Transform pickerHome;
        private readonly List<CustomUIElement> cards = new List<CustomUIElement>();
        private int wheelTarget = -1, hovered = -1, editing = -1;
        private float pointerStillSince;
        private CanvasGroup pickerSurface;
        private int reorderFrom = -1, reorderTo = -1;
        private RectTransform dragCard, insertMark;
        private Vector3 grabOffset;
        private bool toggleMode, closeAfterReorder, secondary, carrying;
        internal static bool RefreshItemDrop { get; set; }
        private static bool Dragging => ItemMouseDragHandler.current?.IsDraggingItem == true ||
            ItemMultiSelectHandler.current?.IsGroupDragging == true || ViewDrag.Carried != null;
        private static bool CanOpen() => CanStart() && (!ShopInput.Busy() || Dragging);
        private Vector3 lastMouse;
        private CustomUIElement nameField;
        private static readonly Color Ink = new Color32(36, 42, 53, 255);
        private static readonly Color Highlight = new Color32(53, 72, 85, 255);
        private static readonly Color Mint = new Color32(120, 218, 195, 255);
        private static string Text(string key) => ModHelper.GetLocalized(Mod.Id, key);

        // The native settings builder takes a literal section ID. Localize its visible header once built.
        [HarmonyPatch(typeof(ModConfigWindow), nameof(ModConfigWindow.Open))]
        private static class SettingsTitle
        {
            private static void Postfix(LoadedMod mod, CustomUIWindow __result)
            {
                if (__result == null || mod?.Manifest.ID != Mod.Id) return;
                __result.SetTitle(Text("mod_name"));
                __result.Get("section_Views")?.SetText(Text("settings_views"));
            }
        }

        internal static void Configure()
        {
            var config = ModConfig.For(Mod.Id);
            toggleShortcut = config.Define("view_toggle", false, "Views", () => Text("view_toggle"));
            shortcut = config.Define("view_key", "LeftAlt", "Views", () => Text("view_key"),
                tooltip: () => Text("view_key_tip"));
        }

        internal static void AddOptions()
        {
            ModHelper.AddGameOptionSection(Mod.Id, "controls", () => Text("mod_name"));
            GameSettings.Key(Mod.Id, shortcut);
            GameSettings.Toggle(Mod.Id, toggleShortcut);
        }

        private static KeyCode Binding
        {
            get
            {
                if (lastBinding != shortcut?.Value)
                {
                    lastBinding = shortcut?.Value;
                    if (!Enum.TryParse(lastBinding, true, out key) || !Enum.IsDefined(typeof(KeyCode), key)) key = KeyCode.None;
                }
                return key;
            }
        }

        private void OnEnable() => instance = this;
        private void OnDisable() { Cancel(); instance = null; }
        private void OnApplicationFocus(bool focused) { if (!focused) Cancel(); }
        private void Cancel()
        {
            PanelViews.EndPreview();
            editing = hovered = wheelTarget = -1;
            nameField = null;
            if (carrying) popup?.Hide();
            carrying = false;
            CloseWindow();
        }

        private static int lastPickerFrame = -1;
        internal static bool ClaimsWheel() => instance != null && (instance.popup != null ||
            lastPickerFrame == Time.frameCount || (Binding != KeyCode.None && Input.GetKeyDown(Binding) && CanOpen()));

        private void CloseWindow()
        {
            if (popup != null) lastPickerFrame = Time.frameCount;
            RestorePickerLayer();
            var window = popup;
            popup = null;
            window?.Close();
            reorderFrom = reorderTo = -1;
            dragCard = insertMark = null;
            pickerSurface = null;
            cards.Clear();
            highlights = null;
        }

        private static bool CanStart() => ShopInput.InStoreView() && WindowsHandler.current != null &&
            CustomUIManager.Instance != null && !InputGuard.SecondaryBlocked() && !MachineStorageCoordinator.IsBusy;

        private void LateUpdate()
        {
            if (!DisplayLink.HasHost) PanelViews.RestoreLoaded();
        }

        private void Update()
        {
            var hotkey = Binding;
            if (popup == null)
            {
                if (hotkey != KeyCode.None && Input.GetKeyDown(hotkey) && CanOpen()) Open();
                return;
            }
            if (!popup.IsAlive || !Application.isFocused || !ShopInput.InStoreView() ||
                Input.GetKeyDown(KeyCode.Escape) || (editing < 0 && (!CanStart() || Input.GetKeyDown(KeyCode.Tab))))
            { Cancel(); return; }
            highlights?.Refresh();
            FollowPointerDisplay();
            if (editing >= 0)
            {
                if ((Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) &&
                    string.IsNullOrEmpty(Input.compositionString)) FinishName();
                return;
            }

            if (reorderFrom >= 0)
            {
                if (!toggleMode && Input.GetKeyUp(hotkey)) closeAfterReorder = true;
                if (Input.GetMouseButtonUp(0)) EndReorder(reorderFrom);
                else TrackReorder();
                return;
            }
            if (carrying && !Dragging) { Cancel(); return; }
            if (!carrying && Dragging) BeginCarry();
            DisplayLink.SamplePointer();
            var raw = Input.mousePosition;
            float wheel = Input.mouseScrollDelta.y;
            if (wheel != 0 || raw != lastMouse) pointerStillSince = Time.unscaledTime;
            if (wheel != 0) Scroll(wheel);
            else if (raw != lastMouse) Hover(CardAtPointer());
            lastMouse = raw;
            bool settled = hovered >= 0 && Time.unscaledTime - pointerStillSince >= .5f;
            pickerSurface.alpha = settled ? .5f : 1f;
            if (settled && hovered < PanelViews.Views.Count && (carrying || !Input.GetMouseButton(0)))
            {
                if (carrying) { Choose(hovered); return; }
                if (hovered != PanelViews.Current)
                {
                    PanelViews.Select(hovered);
                    wheelTarget = hovered;
                    Tint();
                }
            }
            if (toggleMode ? Input.GetKeyDown(hotkey) : Input.GetKeyUp(hotkey))
            {
                if (carrying) FinishCarry();
                else if (wheelTarget == PanelViews.Views.Count) Choose(wheelTarget);
                else Cancel();
            }
        }

        private int CardAtPointer()
        {
            if (DisplayLink.PointerDisplay != (secondary ? 1 : 0) ||
                !RectTransformUtility.RectangleContainsScreenPoint(popup.Rect, DisplayLink.Pointer)) return -1;
            var viewport = cards[0].Rect.GetComponentInParent<ScrollRect>()?.viewport;
            if (viewport != null && !RectTransformUtility.RectangleContainsScreenPoint(viewport, DisplayLink.Pointer))
                return BetweenCards;
            for (int i = 0; i < cards.Count; i++)
                if (RectTransformUtility.RectangleContainsScreenPoint(cards[i].Rect, DisplayLink.Pointer))
                    return i;
            return BetweenCards;
        }

        private void Hover(int index)
        {
            if (hovered == index) return;
            hovered = index;
            if (carrying)
            {
                if (index >= 0) DragTarget(index);
                return;
            }
            if (index != BetweenCards)
                PanelViews.Preview(index >= 0 ? index : wheelTarget == PanelViews.Views.Count ? wheelTarget : PanelViews.Current);
            Tint();
        }

        private void Scroll(float delta)
        {
            int count = PanelViews.Views.Count;
            int start = wheelTarget < 0 ? PanelViews.Current : wheelTarget;
            wheelTarget = (start + (delta > 0 ? -1 : 1) + count + 1) % (count + 1);
            hovered = -1;
            if (carrying) DragTarget(wheelTarget);
            else if (wheelTarget == count) PanelViews.Preview(count);
            else PanelViews.Select(wheelTarget);
            Reveal(wheelTarget);
            Tint();
        }

        private void Open()
        {
            PanelViews.Open();
            toggleMode = toggleShortcut.Value;
            closeAfterReorder = false;
            wheelTarget = -1;
            pointerStillSince = Time.unscaledTime;
            lastMouse = Vector3.positiveInfinity;
            DisplayLink.SamplePointer();
            secondary = DisplayLink.Active && DisplayLink.PointerDisplay == 1;
            Draw();
            if (Dragging) BeginCarry();
        }

        private void BeginCarry()
        {
            carrying = true;
            pickerSurface.blocksRaycasts = false;
            PlaceBelowDrag();
        }

        private void PlaceBelowDrag()
        {
            if (secondary || !carrying || pickerHome != null) return;
            // CustomUI draws above the main drag canvas. Place the picker behind the native drag sprites.
            pickerHome = popup.Rect.parent;
            popup.Rect.SetParent(RenderHandler.current.overlayRoot.rectTransform, true);
            popup.Rect.SetAsFirstSibling();
        }

        private void RestorePickerLayer()
        {
            if (pickerHome != null && popup?.IsAlive == true) popup.Rect.SetParent(pickerHome, true);
            pickerHome = null;
        }

        private void DragTarget(int index)
        {
            wheelTarget = index;
            PanelViews.Preview(index);
            if (ItemMouseDragHandler.current?.IsDraggingItem == true) RefreshItemDrop = true;
            Tint();
        }

        private void FinishCarry()
        {
            if (wheelTarget >= 0) Choose(wheelTarget);
            else Cancel();
        }

        internal static void EndDrop(bool cancelled)
        {
            if (instance?.popup == null || !instance.carrying) return;
            if (cancelled || !Application.isFocused || !CanStart()) instance.Cancel();
            else instance.FinishCarry();
        }

        private void Choose(int index)
        {
            if (reorderFrom >= 0) return;
            PanelViews.Select(index);
            Cancel();
        }

        private void Reveal(int index)
        {
            var scroll = cards[index].Rect.GetComponentInParent<ScrollRect>();
            if (scroll == null || scroll.viewport == null || scroll.content.rect.height <= scroll.viewport.rect.height) return;
            var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(scroll.viewport, cards[index].Rect);
            var viewport = scroll.viewport.rect;
            float offset = bounds.max.y > viewport.yMax ? bounds.max.y - viewport.yMax :
                bounds.min.y < viewport.yMin ? bounds.min.y - viewport.yMin : 0f;
            scroll.verticalNormalizedPosition = Mathf.Clamp01(scroll.verticalNormalizedPosition +
                offset / (scroll.content.rect.height - viewport.height));
        }

        private void Tint()
        {
            for (int id = 0; id < cards.Count; id++)
            {
                var card = cards[id];
                card.SetImageColor(id == hovered || (id == wheelTarget && (carrying || id == PanelViews.Views.Count)) ? Highlight : Ink);
                var frame = card.Rect.Find("Current");
                frame.gameObject.SetActive(id == (wheelTarget == PanelViews.Views.Count || carrying && wheelTarget >= 0 ? wheelTarget : PanelViews.Current));
            }
        }

        private CustomUIBuilder Window(string title)
        {
            CloseWindow();
            var ui = CustomUIManager.Window("ch4acko3_panel_view_picker", title);
            var self = popup = ui.Handle;
            return ui.OnClose(() => { if (popup == self) { popup = null; Cancel(); } })
                .SetDraggable(false).SetCloseOnEscape(true);
        }

        private void Show(CustomUIBuilder ui)
        {
            ui.Center().Show();
            if (secondary) DisplayLink.Register(popup);
        }

        private void FollowPointerDisplay()
        {
            DisplayLink.SamplePointer();
            if (DisplayLink.Active && DisplayLink.PointerDisplay > 1) return;
            bool target = DisplayLink.Active && DisplayLink.PointerDisplay == 1;
            if (target == secondary) return;
            if (target)
            {
                RestorePickerLayer();
                if (!DisplayLink.Register(popup)) { PlaceBelowDrag(); return; }
            }
            else DisplayLink.Unregister(popup);
            secondary = target;
            popup.Center();
            PlaceBelowDrag();
            pointerStillSince = Time.unscaledTime;
        }

        private void Draw(bool keepWindow = false)
        {
            var views = PanelViews.Views;
            if (keepWindow)
            {
                CustomUIBuilder.ClearContainer(popup.ContentRoot);
                cards.Clear();
                pickerSurface.alpha = 1f;
            }
            var ui = keepWindow ? new CustomUIBuilder(CustomUIManager.Instance, popup) : Window(Text("picker"));
            int total = views.Count + 1;
            int columns = Math.Min(total, Columns);
            int rows = (total + columns - 1) / columns;
            int height = 152 + (Math.Min(rows, VisibleRows) - 1) * 94;
            ui.SetSize(18 + columns * 150, height);
            bool scrolling = rows > VisibleRows;
            if (scrolling) ui.BeginScroll(height - 58);
            highlights = null;
            for (int start = 0; start < total; start += columns)
            {
                int length = Math.Min(columns, total - start);
                ui.BeginGrid(length, CardWidth, CardHeight, 8);
                var grid = ui.CurrentContainer.GetComponent<GridLayoutGroup>();
                if (grid != null) grid.padding.left = (columns - length) * 75;
                for (int id = start; id < start + length; id++) AddCard(ui, id);
                ui.End();
            }
            if (scrolling) ui.End();
            pickerSurface = popup.root.GetComponent<CanvasGroup>() ?? popup.root.AddComponent<CanvasGroup>();
            if (keepWindow) CustomUIBuilder.RebuildLayout(popup.ContentRoot);
            else Show(ui);
            if (scrolling)
            {
                Canvas.ForceUpdateCanvases();
                var scroll = cards[0].Rect.GetComponentInParent<ScrollRect>();
                if (scroll != null) scroll.scrollSensitivity = 0f;
                Reveal(PanelViews.Current);
            }
            Tint();
            // The picker remains usable if a preview or an optional integration fails.
            try
            {
                var items = PanelViews.ItemsById();
                bool secondaryLeft = DisplayLink.SecondaryOnLeft();
                highlights = DemandHighlights.TryOpen();
                for (int id = 0; id < views.Count; id++)
                {
                    var thumbnail = new GameObject("Thumbnail", typeof(RectTransform));
                    var frame = (RectTransform)thumbnail.transform;
                    frame.SetParent(cards[id].Rect, false);
                    frame.SetAsFirstSibling();
                    frame.anchorMin = Vector2.zero;
                    frame.anchorMax = Vector2.one;
                    frame.offsetMin = frame.offsetMax = Vector2.zero;
                    try
                    {
                        Preview(frame, views[id], items, secondaryLeft);
                        highlights?.AddCard(frame, views[id], items);
                    }
                    catch (Exception ex)
                    {
                        thumbnail.SetActive(false);
                        Destroy(thumbnail);
                        Debug.LogWarning($"[WindowViews] Skipped thumbnail for view {id}: {ex}");
                    }
                }
                highlights?.Refresh();
            }
            catch (Exception ex)
            {
                highlights = null;
                Debug.LogWarning("[WindowViews] Could not draw view previews: " + ex);
            }
        }

        private void AddCard(CustomUIBuilder ui, int id)
        {
            var views = PanelViews.Views;
            bool create = id == views.Count;
            string label = create ? Text("new_view") : PanelViews.Name(id);
            ui.AddButton(label.Replace('<', '＜').Replace('>', '＞'), () =>
            {
                if (create)
                {
                    PanelViews.AddEmpty();
                    RedrawAfterEdit(id, keepWindow: true);
                }
                else Choose(id);
            });
            var card = ui.Last;
            cards.Add(card);
            card.button.transition = Selectable.Transition.None;
            card.image.sprite = null;
            card.image.type = Image.Type.Simple;
            card.SetTextColor(new Color32(237, 239, 231, 255));
            var caption = Box(card.Rect, new Vector2(.04f,.04f), new Vector2(.96f,.45f), Color.clear);
            foreach (var graphic in card.Rect.GetComponentsInChildren<MaskableGraphic>(true))
            {
                if (graphic is Image) continue;
                var labelRect = graphic.rectTransform;
                labelRect.SetParent(caption, false);
                labelRect.anchorMin = Vector2.zero;
                labelRect.anchorMax = Vector2.one;
                labelRect.offsetMin = labelRect.offsetMax = Vector2.zero;
            }
            if (create)
            {
                Box(card.Rect, new Vector2(.45f,.67f), new Vector2(.55f,.698f), Mint);
                Box(card.Rect, new Vector2(.492f,.60f), new Vector2(.508f,.77f), Mint);
            }
            else
            {
                var gesture = card.button.gameObject.AddComponent<ViewCardGesture>();
                gesture.picker = this;
                gesture.index = id;
                var close = Box(card.Rect, Vector2.one, Vector2.one, new Color32(45, 55, 66, 160));
                close.name = "Remove";
                close.pivot = Vector2.one;
                close.sizeDelta = new Vector2(18, 18);
                close.anchoredPosition = new Vector2(-2, -2);
                var hit = close.GetComponent<Image>();
                hit.raycastTarget = true;
                var button = close.gameObject.AddComponent<Button>();
                button.targetGraphic = hit;
                button.onClick.AddListener(() => { PanelViews.Remove(id); RedrawAfterEdit(id); });
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    var stroke = Box(close, Vector2.one * .5f, Vector2.one * .5f, Color.white);
                    stroke.sizeDelta = new Vector2(9, 1.5f);
                    stroke.localRotation = Quaternion.Euler(0, 0, sign * 45);
                }
            }
            var frame = Box(card.Rect, Vector2.zero, Vector2.one, Color.clear);
            frame.name = "Current";
            float dx = 1.5f / CardWidth, dy = 1.5f / CardHeight;
            Box(frame, Vector2.zero, new Vector2(dx, 1), Color.white);
            Box(frame, new Vector2(1 - dx, 0), Vector2.one, Color.white);
            Box(frame, Vector2.zero, new Vector2(1, dy), Color.white);
            Box(frame, new Vector2(0, 1 - dy), Vector2.one, Color.white);
        }

        internal void BeginReorder(int index, Vector2 press)
        {
            if (popup == null || carrying || editing >= 0 || reorderFrom >= 0) return;
            PanelViews.EndPreview();
            hovered = wheelTarget = -1;
            reorderFrom = index;
            pickerSurface.alpha = 1;
            DisplayLink.SamplePointer();
            var original = cards[index].Rect;
            var relative = Display.RelativeMouseAt(press);
            if (secondary && (int)relative.z == DisplayLink.SecondaryCanvas?.targetDisplay) press = relative;
            grabOffset = original.InverseTransformPoint(press);
            // Keep the floating copy outside both the card grid and the popup's layout group.
            var layer = Box(popup.Rect, Vector2.zero, Vector2.one, Color.clear);
            dragCard = Instantiate(original, layer, true);
            dragCard.anchorMin = dragCard.anchorMax = Vector2.one * .5f;
            var fitter = dragCard.GetComponent<ContentSizeFitter>();
            if (fitter != null) fitter.enabled = false;
            dragCard.sizeDelta = original.rect.size;
            insertMark = Box(layer, Vector2.zero, Vector2.zero, Mint);
            var group = dragCard.GetComponent<CanvasGroup>() ?? dragCard.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.alpha = .8f;
            TrackReorder();
        }

        private void TrackReorder()
        {
            DisplayLink.SamplePointer();
            bool sameScreen = DisplayLink.PointerDisplay == (secondary ? 1 : 0);
            dragCard.gameObject.SetActive(sameScreen);
            if (sameScreen) dragCard.position = DisplayLink.Pointer - dragCard.TransformVector(grabOffset);
            var scroll = cards[reorderFrom].Rect.GetComponentInParent<ScrollRect>();
            bool inside = sameScreen && (scroll == null || RectTransformUtility.RectangleContainsScreenPoint(scroll.viewport, DisplayLink.Pointer));
            if (inside && scroll != null && scroll.content.rect.height > scroll.viewport.rect.height)
            {
                var viewport = scroll.viewport;
                float y = viewport.InverseTransformPoint(DisplayLink.Pointer).y;
                float speed = y > viewport.rect.yMax - 20 ? 1 : y < viewport.rect.yMin + 20 ? -1 : 0;
                scroll.verticalNormalizedPosition = Mathf.Clamp01(scroll.verticalNormalizedPosition +
                    speed * 360f * Time.unscaledDeltaTime / (scroll.content.rect.height - viewport.rect.height));
            }
            reorderTo = -1;
            insertMark.gameObject.SetActive(false);
            if (!inside || !RectTransformUtility.RectangleContainsScreenPoint(popup.Rect, DisplayLink.Pointer)) return;

            // The empty space between cards is a drop target too. Use the nearest edge of the nearest card.
            float distance = float.PositiveInfinity;
            for (int i = 0; i < cards.Count; i++)
            {
                var r = cards[i].Rect;
                Vector2 p = r.InverseTransformPoint(DisplayLink.Pointer);
                var rect = r.rect;
                float dx = Mathf.Max(0, Mathf.Abs(p.x - rect.center.x) - rect.width * .5f);
                float dy = Mathf.Max(0, Mathf.Abs(p.y - rect.center.y) - rect.height * .5f);
                float sqr = dx * dx + dy * dy;
                if (dx > 10 || dy > 8 || sqr >= distance) continue;
                distance = sqr;
                bool after = i < PanelViews.Views.Count && p.x >= rect.center.x;
                int slot = after ? i + 1 : i;
                reorderTo = slot > reorderFrom ? slot - 1 : slot;
                float x = after ? rect.xMax + 4 : rect.xMin - 4;
                insertMark.position = r.TransformPoint(new Vector3(x, rect.center.y));
                insertMark.sizeDelta = new Vector2(3, insertMark.parent.InverseTransformVector(r.TransformVector(Vector3.up * rect.height)).magnitude);
            }
            insertMark.gameObject.SetActive(reorderTo >= 0);
        }

        internal void EndReorder(int index)
        {
            if (reorderFrom != index) return;
            TrackReorder();
            int target = reorderTo;
            if (target >= 0) PanelViews.Move(index, target);
            if (closeAfterReorder || (!toggleMode && Input.GetKeyUp(Binding))) Cancel();
            else RedrawAfterEdit(target >= 0 ? target : index);
        }

        private void RedrawAfterEdit(int index, bool keepWindow = false)
        {
            hovered = wheelTarget = -1;
            lastMouse = Input.mousePosition;
            pointerStillSince = Time.unscaledTime;
            Draw(keepWindow);
            Reveal(Math.Min(index, PanelViews.Views.Count - 1));
        }

        internal void BeginName(int index)
        {
            PanelViews.EndPreview();
            wheelTarget = hovered = -1;
            editing = index;
            var ui = Window(Text("rename"));
            ui.SetSize(306, 148).AddInput(Text("view_name"), PanelViews.Name(index), null);
            nameField = ui.Last;
            ui.BeginGrid(2, 100, 28).AddButton(Text("save"), FinishName).AddButton(Text("cancel"), Cancel).End();
            Show(ui);
            nameField.root.GetComponentInChildren<Selectable>()?.Select();
        }

        private void FinishName()
        {
            if (editing < 0 || nameField == null) return;
            PanelViews.Rename(editing, nameField.GetString());
            Cancel();
        }

        private static void Preview(RectTransform card, PanelViews.View view, Dictionary<int, GameItem> items, bool secondaryLeft)
        {
            bool dual = DisplayLink.Active || view.panels.Exists(p => p.secondary);
            var main = new Vector2(Screen.width, Screen.height);
            int output = DisplayLink.SecondaryCanvas?.targetDisplay ?? 1;
            var secondary = dual && Display.displays.Length > output ? new Vector2(Display.displays[output].systemWidth, Display.displays[output].systemHeight) : main;
            float gap = dual ? 4f : 0f;
            float scale = Mathf.Min((CardWidth - 18f - gap) / (main.x + (dual ? secondary.x : 0f)),
                (CardHeight * .41f) / Mathf.Max(main.y, dual ? secondary.y : 0f));
            float left = (CardWidth - (main.x + (dual ? secondary.x : 0f)) * scale - gap) * .5f;
            for (int i = 0; i < (dual ? 2 : 1); i++)
            {
                bool second = dual && (secondaryLeft ? i == 0 : i == 1);
                var pixels = second ? secondary : main;
                var size = pixels * scale;
                var min = new Vector2(left / CardWidth, .675f - size.y / (2 * CardHeight));
                var screen = Box(card, min, min + new Vector2(size.x / CardWidth, size.y / CardHeight), new Color32(19, 28, 36, 255));
                screen.SetAsFirstSibling();
                left += size.x + gap;
                foreach (var p in view.panels)
                {
                    if (p.secondary != second || !items.TryGetValue(p.item, out var item)) continue;
                    var window = p.examine ? item.examineWindow : item.contentWindow;
                    if (window?.handler == null || window.heightPixels <= 0 || window.widthPixels <= 0) continue;
                    // Saved corners are those of the positioning node. The visible frame starts at its origin.
                    var rect = window.rectTransform;
                    var origin = new Vector2(p.left + p.width * rect.pivot.x, p.bottom + p.height * rect.pivot.y);
                    var source = rect.GetComponentInParent<Canvas>(true)?.rootCanvas;
                    var target = source != null && source.targetDisplay == (second ? output : 0) ? source :
                        second && DisplayLink.Active ? DisplayLink.SecondaryCanvas :
                        RenderHandler.current.windowUICanvas.rootCanvas;
                    var logical = ((RectTransform)target.transform).rect.size;
                    var relative = source == null ? rect.localScale : new Vector3(rect.lossyScale.x / source.transform.lossyScale.x,
                        rect.lossyScale.y / source.transform.lossyScale.y, 1);
                    float width = window.widthPixels * relative.x / logical.x, height = window.heightPixels * relative.y / logical.y;
                    var low = new Vector2(Mathf.Clamp01(origin.x), Mathf.Clamp01(origin.y - height));
                    var high = new Vector2(Mathf.Clamp01(origin.x + width), Mathf.Clamp01(origin.y));
                    if (low.x >= high.x || low.y >= high.y) continue;
                    var mini = Box(screen, low, high, second ? new Color32(70, 123, 122, 255) : new Color32(108, 125, 147, 255));
                    Box(mini, new Vector2(0, Mathf.Clamp01(1f - 20f / window.heightPixels)), Vector2.one,
                        second ? Mint : new Color32(186, 196, 208, 255));
                }
            }
        }

        private static RectTransform Box(RectTransform parent, Vector2 min, Vector2 max, Color color)
        {
            var go = new GameObject("Preview", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            go.GetComponent<LayoutElement>().ignoreLayout = true;
            var image = go.GetComponent<Image>();
            image.raycastTarget = false;
            image.color = color;
            var rect = image.rectTransform;
            rect.SetParent(parent, false);
            rect.anchorMin = min; rect.anchorMax = max;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        private static bool ClaimsStorage() => instance != null && Binding != KeyCode.None &&
            KeyBindHelper.Get("quick_move_storage") == Binding &&
            (instance.popup != null || (Input.GetKeyDown(Binding) && CanOpen()));

        // While the selector owns its key, beginning a drag should have the same stack and selection semantics
        // as picking the item up before opening the selector.
        [HarmonyPatch]
        private static class DragModifiers
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(ItemMouseDragHandler), "StartDrag");
                yield return AccessTools.Method(typeof(ItemMultiSelectHandler), "OnEventPress");
            }

            private static bool ReadKey(KeyCode key) =>
                (instance?.popup == null || key != Binding) && Input.GetKey(key);

            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var getKey = AccessTools.Method(typeof(Input), nameof(Input.GetKey), new[] { typeof(KeyCode) });
                var readKey = AccessTools.Method(typeof(DragModifiers), nameof(ReadKey));
                foreach (var instruction in instructions)
                {
                    if (instruction.Calls(getKey)) instruction.operand = readKey;
                    yield return instruction;
                }
            }
        }

        [HarmonyPatch(typeof(InputActionHandler), nameof(InputActionHandler.UpdateMouseScroll))]
        private static class DragWheel
        {
            [HarmonyPriority(Priority.First)]
            private static bool Prefix() => !ClaimsWheel();
        }

        [HarmonyPatch(typeof(ItemQuickTransferAltHandler1), "OnEventPress")]
        private static class QuickStorage
        {
            private static bool Prefix(ISet<KeyCode> keysPressed) => !keysPressed.Contains(Binding) || !ClaimsStorage();
        }

        [HarmonyPatch(typeof(KeyBindHelper), nameof(KeyBindHelper.GetKey))]
        private static class StorageModifier
        {
            private static bool Prefix(string id) => id != "quick_move_storage" || !ClaimsStorage();
        }
    }
}
