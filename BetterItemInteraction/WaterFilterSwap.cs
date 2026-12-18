using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace BetterItemInteraction
{
    internal static class WaterFilterSwap
    {
        sealed class Swap
        {
            internal ItemMouseDragHandler Handler;
            internal GameItemElement Incoming, Outgoing;
            internal GameInventory Source;
            internal GameSlotInventory PitcherSlot;
            internal GridShape IncomingShape, OutgoingShape;
        }

        delegate void StartDrag(ItemMouseDragHandler handler);
        delegate void MoveDrag(ItemMouseDragHandler handler, Vector3 delta);
        static StartDrag startDrag;
        static MoveDrag moveDrag;
        static GameSlotInventory buffer;
        static Swap pending;

        internal static void Initialize()
        {
            startDrag = AccessTools.MethodDelegate<StartDrag>(AccessTools.Method(typeof(ItemMouseDragHandler), "StartDrag"));
            moveDrag = AccessTools.MethodDelegate<MoveDrag>(AccessTools.Method(typeof(ItemMouseDragHandler), "Drag"));
        }

        [HarmonyPatch(typeof(ItemMouseDragHandler), "EndDrag")]
        static class ExchangeOnDrop
        {
            [HarmonyPriority(Priority.Last)]
            static void Prefix(ItemMouseDragHandler __instance, ref bool __0, GameItemElement ___currentItem,
                ref GameItem ___lastItem, ref GameInventory ___lastInventory, int ___currentRemove)
            {
                if (pending != null && pending.Handler == null) pending = null;
                if (__0 || pending != null || ___lastItem?.identifier != "water_pitcher" || ___lastInventory != null ||
                    ___currentItem == null || ___currentRemove != 1 || ___currentItem.unitCount != 1) return;
                if (RenderHandler.RaycastElement<GameItem>(Input.mousePosition, ___currentItem.fakeBackground) != ___lastItem) return;
                if (!GeneralHelper.MayPlayerInsertInto(___lastItem) || ___currentItem.IsDestroyed() ||
                    !(___lastItem.contentWindow?.childElement is GameSlotInventory slot) ||
                    !(slot.childItem is GameItemElement previous) || previous.unitCount != 1 ||
                    previous == ___currentItem || previous.IsDestroyed() || !previous.MayRemove() || previous.MaxNumRemove() < 1 ||
                    !slot.MayHaveValidInventorySlot(___currentItem) || !slot.MayHaveValidInventorySlot(previous) ||
                    ___currentItem.parentInventory == null || !___currentItem.MayRemove() ||
                    ___lastItem.TryFindOneValidInventorySlot(___currentItem) != null) return;

                var swap = new Swap
                {
                    Handler = __instance, Incoming = ___currentItem, Outgoing = previous,
                    Source = ___currentItem.parentInventory, PitcherSlot = slot,
                    IncomingShape = ___currentItem.modifiedShape.Clone(), OutgoingShape = previous.modifiedShape.Clone()
                };
                if (buffer?.handler == null)
                {
                    buffer = new GameSlotInventory();
                    buffer.handler.gameObject.SetActive(false);
                }
                if (buffer.childItem != null) return;
                bool installed = false;
                try
                {
                    if (!slot.Expel(previous) || !buffer.UncheckedAccept(previous) ||
                        !previous.MayRemove() || previous.MaxNumRemove() < 1) return;
                    var target = slot.TryFindOneValidInventorySlot(swap.Incoming);
                    installed = target?.inventory == slot && target.targetItem == null && target.IsValid() &&
                        target.TryAcceptOnce(1) == 1 && slot.childItem == swap.Incoming;
                }
                finally
                {
                    if (!installed) Restore(swap);
                }
                if (!installed) return;

                pending = swap;
                // Let EndDrag finish the incoming item's native visual cleanup only.
                ___lastItem = null;
                ___lastInventory = null;
                __0 = true;
                ModEntry.Log.Log($"Water pitcher filter exchanged: {swap.Incoming.identifier} installed, {previous.identifier} removed.");
            }
        }

        [HarmonyPatch(typeof(ItemMouseDragHandler), "OnEventMouseMove")]
        static class HoverWhileCarried
        {
            static void Postfix(ItemMouseDragHandler __instance, Vector3 __1, KeyCode ___lastMouseClickedKey)
            {
                if (pending?.Handler == __instance && ___lastMouseClickedKey == KeyCode.None &&
                    __instance.IsDraggingItem && __instance.GetCurrentItem() == pending.Outgoing && !pending.Outgoing.IsDestroyed())
                    moveDrag(__instance, __1);
            }
        }

        [HarmonyPatch(typeof(ItemMouseDragHandler), "OnEventRelease")]
        static class ContinueDrag
        {
            static void Prefix(ItemMouseDragHandler __instance, ISet<KeyCode> __0, ref KeyCode ___lastMouseClickedKey)
            {
                if (pending?.Handler != __instance || __instance.GetCurrentItem() != pending.Outgoing ||
                    !__0.Contains(__instance.key)) return;
                ___lastMouseClickedKey = __instance.key;
                moveDrag(__instance, Vector3.zero);
            }

            static void Postfix(ItemMouseDragHandler __instance, ref GameItemElement ___currentItem)
            {
                if (pending?.Handler != __instance || ___currentItem != null || __instance.IsDraggingItem) return;
                var outgoing = pending.Outgoing;
                if (outgoing.parentInventory != buffer) { pending = null; return; }

                // Native reset leaves the button unset. The next primary release places this item.
                ___currentItem = outgoing;
                startDrag(__instance);
            }
        }

        [HarmonyPatch(typeof(ItemMouseDragHandler), "OnEventReset")]
        static class CancelDrag
        {
            static bool Prefix(ItemMouseDragHandler __instance) => pending?.Handler != __instance ||
                !__instance.IsDraggingItem || __instance.GetCurrentItem() != pending.Outgoing || Undo();
        }

        // The native swap buffer is shared, and standalone inventories are not saved.
        [HarmonyPatch]
        static class SettleBeforeSave
        {
            static IEnumerable<System.Reflection.MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(PlayerStore), nameof(PlayerStore.SaveGame));
                yield return AccessTools.Method(typeof(SaveManager), nameof(SaveManager.Save));
            }

            static bool Prefix() => CancelCarry();
        }

        internal static bool CancelCarry()
        {
            if (pending == null) return true;
            if (pending.Handler == null) { pending = null; return true; }
            var handler = pending.Handler;
            if (!Undo()) return false;
            handler.Cancel();
            return true;
        }

        static bool Undo()
        {
            var swap = pending;
            if (swap.Incoming.parentInventory != swap.PitcherSlot || swap.Outgoing.parentInventory != buffer ||
                swap.Source.TryInventorySlot(swap.Incoming, swap.IncomingShape, null)?.IsValid() != true)
            {
                ModEntry.Log.Warning("Cannot return the exchanged filters to their original slots. Place the held filter first.");
                return false;
            }
            Restore(swap);
            pending = null;
            return true;
        }

        static void Restore(Swap swap)
        {
            RestoreItem(swap.Incoming, swap.Source, swap.IncomingShape);
            RestoreItem(swap.Outgoing, swap.PitcherSlot, swap.OutgoingShape);
        }

        static void RestoreItem(GameItem item, GameInventory inventory, GridShape shape)
        {
            if (item.parentInventory == inventory) return;
            if (item.parentInventory != null && !item.parentInventory.Expel(item))
                throw new InvalidOperationException("Could not detach a filter during exchange rollback.");
            item.modifiedShape = shape;
            if (!inventory.UncheckedAccept(item)) throw new InvalidOperationException("Could not restore a filter to its original slot.");
        }
    }
}
