using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace SecondScreen
{
    internal static class AppraisalDisplay
    {
        private const string Owner = "mod.ch4acko3_second_screen_prototype.appraisal";
        private static readonly Harmony patches = new Harmony(Owner);
        private static MethodInfo update;
        internal static void Enable()
        {
            if (update != null) return;
            foreach (var mod in ModLoader.Mods)
            {
                if (!mod.IsEnabled || mod.Manifest.ID != "kale.appraisal_assistant" || mod.Assembly == null) continue;
                var type = mod.Assembly.GetType("AppraisalAssistant.ResultWindow");
                if (type == null) return;
                var method = AccessTools.DeclaredMethod(type, "Update");
                if (method == null || method.GetParameters().Length < 2 ||
                    method.GetParameters()[0].ParameterType != typeof(object) ||
                    method.GetParameters()[1].ParameterType != typeof(bool) ||
                    AccessTools.DeclaredField(type, "window")?.FieldType != typeof(CustomUIWindow)) return;
                try
                {
                    patches.Patch(method, postfix: new HarmonyMethod(typeof(AppraisalDisplay), nameof(Follow)));
                    update = method;
                }
                catch (Exception error) { Debug.LogWarning("[SecondScreen] Appraisal Assistant: " + error.Message); }
                return;
            }
        }

        private static void Follow(object __instance, object __0, bool __1, CustomUIWindow ___window)
        {
            if (__1 && __0 is GameItemElement item && item.handler != null)
                SecondScreenApi.Register(___window, WindowPlacement.FollowSource, item.handler.transform);
            else
                SecondScreenApi.Unregister(___window);
        }

        internal static void Disable()
        {
            if (update != null) patches.Unpatch(update, HarmonyPatchType.Postfix, Owner);
            update = null;
        }
    }
}
