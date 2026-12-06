using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace SecondScreen
{
    [HarmonyPatch]
    internal static class EscapeTargets
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(StoreUIManager), "CloseTopmostEscapeTarget");
            yield return AccessTools.Method(typeof(WindowsHandler), "CloseLastClosableWindows");
            yield return AccessTools.Method(typeof(CustomUIManager), "HandleEscape");
            yield return AccessTools.Method(typeof(CustomUIManager), nameof(CustomUIManager.HasEscapeTarget));
        }

        private static bool Native(PixelWindow window) => window.canMove && !Desktop.Contains(window);
        private static bool Custom(CustomUIWindow window) => window.closeOnEscape && !Desktop.IsSecondary(window.Rect);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var movable = AccessTools.Field(typeof(PixelWindow), nameof(PixelWindow.canMove));
            var closable = AccessTools.Field(typeof(CustomUIWindow), nameof(CustomUIWindow.closeOnEscape));
            foreach (var instruction in instructions)
            {
                if (instruction.LoadsField(movable) || instruction.LoadsField(closable))
                {
                    var method = instruction.LoadsField(movable) ? nameof(Native) : nameof(Custom);
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(EscapeTargets), method);
                }
                yield return instruction;
            }
        }
    }
}
