using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Newtonsoft.Json;

namespace PreviousTenantGift
{
    internal static class GiftBag
    {
        internal const string ItemId = ModEntry.Id + ".satchel";
        private static NightSettlement settlement;

        internal static void Register(ModItemDirectory directory) => directory.Add(ItemId, Create);

        private static GameItem Create()
        {
            var bag = DirectoryMaster.GetFactory<GameItem>("satchel")();
            bag.name = ModEntry.Local("赠礼挎包", "Gift Satchel");
            bag.shortDescription = ModEntry.Local(
                "装入礼物，再把挎包放入垃圾箱。成功过夜后，导师会把礼物交给下一任房主。",
                "Pack your gift and leave the satchel in the trash. After you sleep, the Mentor will pass it on to the next tenant.");
            return bag;
        }

        private static bool IsBag(GameItem item) => item?.identifier == ItemId;

        private static bool HasBag(PlayerStore store) =>
            store.FindAllItem(false).Any(item => IsBag(item) && GeneralHelper.IsItemOwned(item)) ||
            GraphUtils.FindAllChildrenType<GameItem>(EmporiumEntry.Instance.trashcan, IsBag, null).Count != 0;

        internal static void Stock(List<GameItem> ownedItems)
        {
            var store = PlayerStore.Instance;
            if (!ownedItems.Any(IsBag) && !HasBag(store) &&
                !EmporiumEntry.Instance.frontInvinvElement.childItems.Any(IsBag))
                store.TryAddDirectSellingItemToTable(ItemId, false, false, false, 0);
        }

        [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.BuyItem))]
        private static class BuyItem
        {
            private static bool Prefix(PlayerStore __instance, GameItem __0) =>
                !IsBag(__0) || !HasBag(__instance);
        }

        internal static void Stage()
        {
            var store = PlayerStore.Instance;
            var trash = EmporiumEntry.Instance.trashcan?.contentWindow?.child as GameGridInventory;
            if (settlement == null || trash == null)
                return;

            var bag = trash.childItems.FirstOrDefault(item => IsBag(item) &&
                item.contentWindow.child.children.Count > 0);
            if (bag == null)
                return;

            try
            {
                var batch = GiftItems.Capture(bag);
                var receipt = new GiftSubmission
                {
                    run = store.runID,
                    targetDay = StoreStation.GetDayCounter() + 1,
                    previousBatch = GiftLedger.ReadLatest()?.id,
                    batch = batch
                };
                var json = JsonConvert.SerializeObject(receipt);
                settlement.PreviousReceipt = ModHelper.GetModData(ModEntry.Id, GiftLedger.SubmissionKey);
                bag.CloseContentWindow(true);
                settlement.Bag = bag;
                settlement.Trash = trash;
                settlement.TargetDay = receipt.targetDay;
                ModHelper.SetModData(ModEntry.Id, GiftLedger.SubmissionKey, json);
                trash.Expel(bag);
            }
            catch (Exception error)
            {
                ModEntry.Warn($"Gift satchel could not be staged: {error}");
            }
            finally
            {
                if (settlement.Bag == bag && bag.parentInventory != null)
                {
                    settlement.RestoreReceipt();
                    settlement.Bag = null;
                }
            }
        }

        // Keep the entire parcel recoverable if capture fails, including items in inner containers.
        [HarmonyPatch(typeof(PlayerStore), "IsKeptInTrash")]
        private static class KeepUnsubmittedParcel
        {
            private static void Postfix(GameItem __0, ref bool __result)
            {
                if (!__result)
                    __result = IsBag(__0) || GraphUtils.FindParentType<GameItem>(__0, IsBag, null) != null ||
                        GraphUtils.FindAllChildrenType<GameItem>(__0, IsBag, null).Count > 0;
            }
        }

        [HarmonyPatch("EndOfDayUIManager+<>c__DisplayClass27_0", "<OnEndDayButtonClick>b__0")]
        private sealed class NightSettlement
        {
            internal GameItem Bag;
            internal GameGridInventory Trash;
            internal string PreviousReceipt;
            internal int TargetDay;
            internal bool Saved;

            private static void Prefix() => settlement = new NightSettlement();

            private static void Finalizer()
            {
                var night = settlement;
                settlement = null;
                if (night?.Bag == null)
                    return;
                if (night.Saved)
                {
                    night.Bag.Destroy();
                    return;
                }

                // The save failed or vanilla ended the run before the save call.
                night.RestoreReceipt();
                try
                {
                    if (!night.Trash.UncheckedAccept(night.Bag))
                        ModEntry.Warn("Failed to return the unsaved gift satchel to the trash.");
                }
                catch (Exception error)
                {
                    ModEntry.Warn($"Error returning the unsaved gift satchel: {error}");
                }
            }

            internal void RestoreReceipt()
            {
                if (string.IsNullOrEmpty(PreviousReceipt))
                    ModHelper.RemoveModData(ModEntry.Id, GiftLedger.SubmissionKey);
                else
                    ModHelper.SetModData(ModEntry.Id, GiftLedger.SubmissionKey, PreviousReceipt);
            }
        }

        // SaveGame catches I/O failures. The slot writer returns only after ES3Writer.Save.
        [HarmonyPatch(typeof(PlayerStore), "WriteSlotFile")]
        private static class SlotWritten
        {
            private static void Postfix(PlayerStore __instance)
            {
                if (settlement?.Bag != null && settlement.TargetDay == StoreStation.GetDayCounter())
                    settlement.Saved = true;
                GiftLedger.Publish(__instance);
            }
        }
    }
}


