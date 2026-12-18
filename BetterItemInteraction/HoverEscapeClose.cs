using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;

namespace BetterItemInteraction
{
    internal static class HoverEscapeClose
    {
        static bool installed;
        internal static ConfigEntry<bool> Enabled;

        internal static void Install(string owner)
        {
            if (installed) return;
            var target = AccessTools.Method(typeof(StoreUIManager), "CloseTopmostEscapeTarget");
            var rewrite = AccessTools.Method(typeof(HoverEscapeClose), nameof(Rewrite));
            var harmony = new Harmony(owner);
            try
            {
                if (target == null) throw new InvalidOperationException("ESC target selector changed");
                harmony.Patch(target, transpiler: new HarmonyMethod(rewrite));
                installed = true;
                ModEntry.Log.Log("ESC candidate patch installed; owner=" + owner + "; native returns and CustomUI dispatch unchanged");
            }
            catch (Exception e)
            {
                if (target != null) harmony.Unpatch(target, rewrite);
                ModEntry.Log.Log("ESC candidate patch failed; feature disabled: " + e);
            }
        }

        static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var locals = original.GetMethodBody().LocalVariables;
            if (locals.Count < 3 || locals[0].LocalType != typeof(PixelWindow) ||
                locals[1].LocalType != typeof(GameObject) || locals[2].LocalType != typeof(long))
                throw new InvalidOperationException("ESC candidate locals changed");
            var sites = Enumerable.Range(0, code.Count - 7).Where(i =>
                Equals(code[i].opcode, OpCodes.Ldloc_0) && Equals(code[i + 1].opcode, OpCodes.Brtrue_S) &&
                Equals(code[i + 2].opcode, OpCodes.Ldloc_1) && Equals(code[i + 3].opcode, OpCodes.Ldnull) &&
                code[i + 4].operand is MethodInfo equality && equality.Name == "op_Equality" &&
                equality.DeclaringType == typeof(UnityEngine.Object) && Equals(code[i + 5].opcode, OpCodes.Brfalse_S) &&
                Equals(code[i + 6].opcode, OpCodes.Ldc_I4_0) && Equals(code[i + 7].opcode, OpCodes.Ret)).ToArray();
            if (sites.Length != 1 ||
                code.Count(i => i.Calls(AccessTools.Method(typeof(WindowsHandler), nameof(WindowsHandler.CloseWindow)))) != 1)
                throw new InvalidOperationException("ESC candidate merge or close call changed");
            int site = sites[0];
            // Preserve the original branches, return values, labels and exception boundaries.
            code[site].opcode = OpCodes.Ldarg_0;
            code.InsertRange(site + 1, new[] {
                new CodeInstruction(OpCodes.Ldloca_S, (byte)0),
                new CodeInstruction(OpCodes.Ldloca_S, (byte)1),
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(HoverEscapeClose), nameof(Choose)))
            });
            return code;
        }

        static PixelWindow Choose(StoreUIManager ui, ref PixelWindow pixel, ref GameObject paper)
        {
            if (!Enabled.Value) return pixel;
            if (pixel == null && paper == null) return pixel;
            if (ui.confirmPanelUIManager?.panel?.activeInHierarchy == true ||
                ui.closeShutterConfirmationPanel?.activeInHierarchy == true ||
                ui.backgroundBlocking?.activeInHierarchy == true ||
                (CustomUIManager.Instance != null && CustomUIManager.Instance.HasEscapeTarget()))
                return pixel;

            if (EventSystem.current == null) return pixel;
            var panels = ui.paperUICanvasObject.transform.Cast<Transform>().Select(t => t.gameObject)
                .Concat(UIDragHandler.GetActiveDockedPanels(ui.paperUICanvasObject.transform))
                .Where(p => p.activeInHierarchy).Distinct().ToList();
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = Input.mousePosition }, hits);
            foreach (var hit in hits)
            {
                var obj = hit.gameObject;
                if (obj == null) continue;
                var window = obj.GetComponentInParent<TreeNodeRender>()?.FindParentElement<PixelWindow>();
                if (window != null)
                {
                    if (!window.canMove || !WindowsHandler.ContainsWindow(window) ||
                        !window.IsVisible() || !window.handler.gameObject.activeInHierarchy)
                        return pixel;
                    pixel = window;
                    paper = null;
                    return pixel;
                }
                for (var parent = obj.transform; parent != null; parent = parent.parent)
                {
                    if (!panels.Contains(parent.gameObject)) continue;
                    pixel = null;
                    paper = parent.gameObject;
                    return pixel; // The native branch retains negotiation/phone-specific close methods.
                }
                if (obj.GetComponentInParent<StoreUI>() != null ||
                    ExecuteEvents.GetEventHandler<IPointerDownHandler>(obj) != null ||
                    ExecuteEvents.GetEventHandler<IPointerClickHandler>(obj) != null)
                    return pixel;
            }
            return pixel;
        }
    }
}
