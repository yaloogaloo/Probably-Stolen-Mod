using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace BetterItemInteraction
{
    [HarmonyPatch]
    internal static class MultiQuickTransfer
    {
        static readonly FieldInfo stateField = AccessTools.Field(typeof(ItemMultiSelectHandler), "state");
        static readonly FieldInfo itemsField = AccessTools.Field(typeof(ItemMultiSelectHandler), "selectedItems");
        delegate void InventoryRelease(ItemQuickTransferHandler handler, ISet<KeyCode> keys);
        delegate void StorageRelease(ItemQuickTransferAltHandler1 handler, ISet<KeyCode> keys);
        delegate void Prune(ItemMultiSelectHandler handler);
        static InventoryRelease inventoryRelease;
        static StorageRelease storageRelease;
        static Prune prune;
        static bool preserveSelection;
        static GameItemElement replayItem;

        internal static void Initialize()
        {
            inventoryRelease = AccessTools.MethodDelegate<InventoryRelease>(
                AccessTools.Method(typeof(ItemQuickTransferHandler), "OnEventRelease"));
            storageRelease = AccessTools.MethodDelegate<StorageRelease>(
                AccessTools.Method(typeof(ItemQuickTransferAltHandler1), "OnEventRelease"));
            prune = AccessTools.MethodDelegate<Prune>(
                AccessTools.Method(typeof(ItemMultiSelectHandler), "PruneSelection"));
        }

        static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(ItemQuickTransferHandler), "OnEventPress");
            yield return AccessTools.Method(typeof(ItemQuickTransferHandler), "OnEventRelease");
            yield return AccessTools.Method(typeof(ItemQuickTransferAltHandler1), "OnEventPress");
            yield return AccessTools.Method(typeof(ItemQuickTransferAltHandler1), "OnEventRelease");
        }

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var resets = code.Where(i => i.Calls(AccessTools.Method(typeof(InputActionManager), "ResetAfter"))).ToList();
            if (resets.Count != 1) throw new InvalidOperationException("Unexpected quick-transfer ResetAfter count: " + resets.Count);
            resets[0].opcode = OpCodes.Call;
            resets[0].operand = AccessTools.Method(typeof(MultiQuickTransfer), nameof(ResetAfter));
            if (original.Name == "OnEventRelease")
            {
                var raycast = AccessTools.Method(typeof(RenderHandler), "RaycastElement").MakeGenericMethod(typeof(GameItemElement));
                var sites = code.Where(i => i.Calls(raycast)).ToList();
                if (sites.Count != 1) throw new InvalidOperationException("Unexpected quick-transfer item raycast count");
                code.Insert(code.IndexOf(sites[0]) + 1, new CodeInstruction(OpCodes.Call,
                    AccessTools.Method(typeof(MultiQuickTransfer), nameof(ReleasedItem))));
            }
            return code;
        }

        static GameItemElement ReleasedItem(GameItemElement original) => replayItem ?? original;

        internal static List<GameItemElement> Items(ItemMultiSelectHandler multi) =>
            (List<GameItemElement>)itemsField.GetValue(multi);

        internal static bool Ready(ItemMultiSelectHandler multi) =>
            multi != null && Convert.ToInt32(stateField.GetValue(multi)) == 3 && Items(multi).Count > 1;

        internal static void PruneSelection(ItemMultiSelectHandler multi) => prune(multi);

        static void ResetAfter(InputActionManager manager, InputActionHandler source)
        {
            bool previous = preserveSelection;
            preserveSelection = Ready(ItemMultiSelectHandler.current);
            try { manager.ResetAfter(source); }
            finally { preserveSelection = previous; }
        }

        // Replays the native handler, not its business rules, in selection-list order.
        static bool Prefix(InputActionHandler __instance, MethodBase __originalMethod, ISet<KeyCode> __0,
            ref GameItem ___currentItem, ref bool ___isQuickTransfer)
        {
            if (__originalMethod.Name != "OnEventRelease" || replayItem != null || !___isQuickTransfer)
                return true;
            var multi = ItemMultiSelectHandler.current;
            var ctrl = __instance as ItemQuickTransferHandler;
            var alt = __instance as ItemQuickTransferAltHandler1;
            var mouseKey = ctrl != null ? ctrl.key : alt.key;
            if (!__0.Contains(mouseKey) || !Ready(multi)) return true;
            var clicked = RenderHandler.RaycastElement<GameItemElement>(Input.mousePosition);
            if (clicked == null || !ReferenceEquals(clicked, ___currentItem) || !Items(multi).Contains(clicked))
                return true;

            var selected = Items(multi).ToArray();
            try
            {
                foreach (var item in selected)
                {
                    if (item == null || item.IsDestroyed()) continue;
                    replayItem = item;
                    ___currentItem = item;
                    ___isQuickTransfer = true;
                    if (ctrl != null) inventoryRelease(ctrl, __0); else storageRelease(alt, __0);
                }
            }
            finally
            {
                replayItem = null;
                ___currentItem = null;
                prune(multi); // Original pruning retains failed items and removes moved/destroyed ones.
            }
            return false;
        }

        [HarmonyPatch(typeof(ItemMultiSelectHandler), "OnEventReset")]
        static class PreserveShortcutSelection
        {
            static bool Prefix() => !(preserveSelection && Ready(ItemMultiSelectHandler.current));
        }

        [HarmonyPatch(typeof(ItemMultiSelectHandler), "OnEventPress")]
        static class SelectedModifierClick
        {
            static bool Prefix(ItemMultiSelectHandler __instance, ISet<KeyCode> __0)
            {
                if (!Ready(__instance) || !__0.Contains(__instance.key)) return true;
                bool modifier = Input.GetKey(KeyBindHelper.Get("quick_move_inventory")) ||
                    Input.GetKey(KeyBindHelper.Get("quick_move_storage"));
                if (!modifier) return true;
                var clicked = RenderHandler.RaycastElement<GameItemElement>(Input.mousePosition);
                return clicked == null || !Items(__instance).Contains(clicked);
            }
        }
    }
}
