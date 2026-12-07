using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace WindowViews
{
    internal sealed class DemandDot : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            mesh.AddVert(rect.center, color, Vector2.zero);
            const int sides = 20;
            for (int i = 0; i < sides; i++)
            {
                float angle = i * (2f * Mathf.PI / sides);
                mesh.AddVert(rect.center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (rect.width / 2),
                    color, Vector2.zero);
                mesh.AddTriangle(0, 1 + (i + 1) % sides, 1 + i);
            }
        }
    }

    internal sealed class DemandHighlights
    {
        private readonly LoadedMod mod;
        private readonly Func<bool> isOn;
        private readonly Func<bool> alwaysIllegal;
        private readonly Func<GameItem, bool> inShop;
        private readonly Func<StoreClient> currentClient;
        private readonly Func<StoreClient, GameItem, int> classify;
        private readonly Func<int, Color> colorOf;
        private readonly FieldInfo delayUntil;
        private readonly List<(DemandDot dot, List<GameItem> owners)> cards = new List<(DemandDot, List<GameItem>)>();
        private readonly Dictionary<GameItem, int> styles = new Dictionary<GameItem, int>();
        private float nextRefresh;

        internal static DemandHighlights TryOpen()
        {
            foreach (var mod in ModLoader.Mods)
            {
                if (!mod.IsEnabled || mod.Manifest.ID != "hollow.clientdemandhighlight" || mod.Assembly == null) continue;
                try { return new DemandHighlights(mod); }
                catch (Exception e) { Debug.LogWarning("[SecondScreen] Client Demand Highlight: " + e.Message); }
            }
            return null;
        }

        private DemandHighlights(LoadedMod mod)
        {
            this.mod = mod;
            const string ns = "ClientDemandHighlight.";
            const string line = ns + "Extensions.DemandLine.";
            var rules = mod.Assembly.GetType(line + "DemandRules", true);
            var painter = mod.Assembly.GetType(line + "BorderPainter", true);
            var palette = mod.Assembly.GetType(line + "OutlineStyleExtensions", true);
            isOn = Bind<Func<bool>>(AccessTools.DeclaredMethod(mod.Assembly.GetType(ns + "Core", true), "get_IsOn"));
            alwaysIllegal = Bind<Func<bool>>(AccessTools.DeclaredMethod(mod.Assembly.GetType(ns + "Config", true), "get_AlwaysHighlightIllegal"));
            inShop = Bind<Func<GameItem, bool>>(AccessTools.DeclaredMethod(painter, "InShopInventory"));
            currentClient = Bind<Func<StoreClient>>(AccessTools.DeclaredMethod(rules, "CurrentClient"));
            classify = Bind<Func<StoreClient, GameItem, int>>(AccessTools.DeclaredMethod(rules, "Classify"));
            colorOf = Bind<Func<int, Color>>(AccessTools.DeclaredMethod(palette, "ColorOf"));
            delayUntil = AccessTools.DeclaredField(painter, "_delayUntil");
        }

        private static T Bind<T>(MethodInfo method) where T : Delegate =>
            (T)(method ?? throw new MissingMethodException("Highlight API changed"))
                .CreateDelegate(typeof(T));

        internal void AddCard(RectTransform card, PanelViews.View view, Dictionary<int, GameItem> items)
        {
            var owners = new List<GameItem>();
            foreach (var panel in view.panels)
                if (!panel.examine && items.TryGetValue(panel.item, out var owner) &&
                    (owner.IsTag("CONTAINER_TAG") || owner.IsGameItemType("MACHINE")))
                    owners.Add(owner);
            if (owners.Count == 0) return;
            var go = new GameObject("Demand", typeof(RectTransform), typeof(DemandDot), typeof(LayoutElement));
            go.GetComponent<LayoutElement>().ignoreLayout = true;
            var dot = go.GetComponent<DemandDot>();
            dot.raycastTarget = false;
            var rect = dot.rectTransform;
            rect.SetParent(card, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(6, -6);
            rect.sizeDelta = new Vector2(9, 9);
            dot.enabled = false;
            cards.Add((dot, owners));
        }

        internal void Refresh()
        {
            if (cards.Count == 0 || Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + .4f;
            try
            {
                styles.Clear();
                var client = currentClient();
                bool show = mod.IsEnabled && isOn() && (client != null || alwaysIllegal()) &&
                    (delayUntil == null || Time.unscaledTime >= (float)delayUntil.GetValue(null));
                foreach (var (dot, owners) in cards)
                {
                    int strongest = 0;
                    if (show)
                        foreach (var owner in owners)
                        {
                            if (!styles.TryGetValue(owner, out int style))
                                styles[owner] = style = ContentsStyle(owner, client);
                            strongest = Math.Max(strongest, style);
                        }
                    dot.enabled = strongest != 0;
                    if (dot.enabled) dot.color = colorOf(strongest);
                }
            }
            catch (Exception e)
            {
                foreach (var card in cards) card.dot.enabled = false;
                cards.Clear();
                Debug.LogWarning("[SecondScreen] Client Demand Highlight: " + e.Message);
            }
        }

        private int ContentsStyle(GameItem owner, StoreClient client)
        {
            if (owner.contentWindow?.handler == null || !inShop(owner)) return 0;
            int strongest = 0;
            // Stop at each displayed item. The highlight mod handles nested contents and excluded machine slots.
            foreach (var item in GraphUtils.FindChildrenType<GameItem>(owner.contentWindow))
                strongest = Math.Max(strongest, classify(client, item));
            return strongest;
        }
    }
}
