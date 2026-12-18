using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace BetterItemInteraction
{
    // Operation-scoped routing only. Never changes inventory rules or scene/UI state.
    internal static class VendingSceneDrop
    {
        static GameItem machine;
        internal static GameGridInventory Inventory;

        internal static void Reset() { machine = null; Inventory = null; }

        internal static GameItem ResolveTarget(GameItem original, TreeNodeRender ignore = null)
        {
            if (original != null || EventSystem.current == null) return original;
            // An explicit inventory beneath the pointer always keeps its original route.
            if (RenderHandler.RaycastFindParentElement<GameInventory>(Input.mousePosition, ignore) != null)
                return original;
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = Input.mousePosition }, hits);
            foreach (var hit in hits)
            {
                var obj = hit.gameObject;
                if (ignore != null && obj.transform.IsChildOf(ignore.transform)) continue;
                var scene = obj.GetComponentInParent<StoreVendingMachine>();
                if (scene == null || !scene.isActiveAndEnabled) return original;
                machine = EmporiumEntry.Instance.vendingMachineElement?.childItem;
                Inventory = machine == null ? null : VendingMachineHelper.GetVendingInventory(machine);
                return Inventory == null ? original : machine;
            }
            return original;
        }

        // Exact one-argument signature used by the group-drop transpiler.
        internal static GameItem ResolveGroupTarget(GameItem original) => ResolveTarget(original);

        internal static bool IsTarget(GameItem target) => Inventory != null && ReferenceEquals(target, machine);

        internal static SlotMarker FindSlot(GameItem item)
        {
            bool allowed = GeneralHelper.MayPlayerInsertInto(Inventory) && Inventory.MayHaveValidInventorySlot(item);
            return allowed ? Inventory.TryFindOneValidInventorySlot(item) : null;
        }

        internal static int StoreGroup(GameItem item, int amount)
        {
            int requested = amount < 0 ? item.unitCount : amount;
            if (FindSlot(item) == null) return requested;
            return GraphUtils.TryAcceptAll(Inventory, item, amount);
        }
    }
}
