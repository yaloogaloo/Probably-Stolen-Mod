using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace BetterItemInteraction
{
    [HarmonyPatch(typeof(StoreUIManager), "TryTrashHoveredItem")]
    internal static class MultiTrash
    {
        delegate void NativeTrash(StoreUIManager ui);
        static NativeTrash trash;
        static GameItemElement selectedTarget;

        internal static void Initialize() =>
            trash = AccessTools.MethodDelegate<NativeTrash>(
                AccessTools.Method(typeof(StoreUIManager), "TryTrashHoveredItem"));

        static bool Prefix(StoreUIManager __instance)
        {
            var multi = ItemMultiSelectHandler.current;
            if (selectedTarget != null || !MultiQuickTransfer.Ready(multi))
                return true;

            MultiQuickTransfer.PruneSelection(multi);
            if (!MultiQuickTransfer.Ready(multi)) return true;

            var selection = MultiQuickTransfer.Items(multi).Distinct().ToArray();
            try
            {
                foreach (var item in selection)
                {
                    if (item == null || item.IsDestroyed()) continue;
                    selectedTarget = item;
                    trash(__instance);
                }
            }
            finally
            {
                selectedTarget = null;
                MultiQuickTransfer.PruneSelection(multi);
            }
            return false;
        }

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var raycast = AccessTools.Method(typeof(RenderHandler), nameof(RenderHandler.RaycastElement))
                .MakeGenericMethod(typeof(GameItem));
            // Each replay passes its selected item to the original checks and transfer.
            code.Single(instruction => instruction.Calls(raycast)).operand =
                AccessTools.Method(typeof(MultiTrash), nameof(ResolveTarget));
            return code;
        }

        static GameItem ResolveTarget(Vector2 position, TreeNodeRender root) =>
            selectedTarget ?? RenderHandler.RaycastElement<GameItem>(position, root);
    }
}
