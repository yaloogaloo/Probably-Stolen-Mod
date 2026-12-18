using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace SharedStorageChestV2
{
    internal static class DoctorSales
    {
        private const string Receipt = "purchased";
        private static GameItem offer;
        private static bool purchaseObserved;
        private static bool receiptPublished;

        internal static void Reset()
        {
            offer = null;
            purchaseObserved = false;
            receiptPublished = false;
        }

        internal static void OfferChest(List<GameItem> owned)
        {
            try
            {
                var store = PlayerStore.Instance;
                if (store == null || !store.IsPropertyPaid ||
                    !owned.Any(item => item.identifier == "deed") ||
                    purchaseObserved || HasSlotReceipt() || HasReceipt(store) ||
                    ChestSession.FindOwnedChests().Length != 0)
                    return;

                if (offer?.parentInventory != null)
                    return;

                var chest = DirectoryMaster.Item(ModEntry.ChestId, true);
                if (chest == null)
                    return;
                chest.EnableTag(ModEntry.Marker, false);
                ChestSize.TryApply(chest);
                chest.unitValue = 5000;
                chest.unitBaseValue = 5000;
                if (store.TryAddDirectSellingItemToTable(chest, false, false, false, 0))
                    offer = chest;
            }
            catch (Exception error)
            {
                ModEntry.Warn("博士上架失败", error);
            }
        }

        internal static GameItem CurrentOffer => offer?.parentInventory != null ? offer : null;

        internal static GameItem OfferedByDoctor(PlayerStore store) =>
            ModEntry.Enabled && offer?.parentInventory != null &&
            !GeneralHelper.IsItemOwned(offer) &&
            store.currentClientInstance?.GetClientBlueprint()?.identifier is "inventor" or "inventorStorage"
                ? offer : null;

        internal static void Bought(GameItem chest)
        {
            if (chest == null)
                return;
            try
            {
                if (!GeneralHelper.IsItemOwned(chest))
                    return;

                offer = null;
                purchaseObserved = true;
                ChestSession.OnPurchased(chest);
                ModHelper.SetModDataBool(ModEntry.Id, Receipt, true);
            }
            catch (Exception error)
            {
                ModEntry.Warn("登记博士成交失败", error);
            }
        }

        private static bool HasSlotReceipt() =>
            ModHelper.GetModDataBool(ModEntry.Id, Receipt) ||
            !string.IsNullOrEmpty(ModHelper.GetModData(ModEntry.LegacyId, ModEntry.LegacyReceipt, ""));

        // Adopt evidence from the loaded or newly saved vanilla slot for older dates of this run.
        internal static void PublishReceipt(PlayerStore store, bool ownsChest)
        {
            if (receiptPublished || !(purchaseObserved || ownsChest || HasSlotReceipt()))
                return;

            purchaseObserved = true;
            var source = SnapshotFiles.SourceKey(store);
            var file = ReceiptFile(source);
            if (!HasReceipt(store))
            {
                ModHelper.WriteModDataFileText(ModEntry.Id, file, source);
                if (ModHelper.ReadModDataFileText(ModEntry.Id, file) != source)
                    throw new InvalidOperationException("购买收据读回不一致");
            }
            receiptPublished = true;
        }

        private static bool HasReceipt(PlayerStore store)
        {
            var source = SnapshotFiles.SourceKey(store);
            var file = ReceiptFile(source);
            if (!ModHelper.ModDataFileExists(ModEntry.Id, file))
                return false;
            if (ModHelper.ReadModDataFileText(ModEntry.Id, file) != source)
                throw new InvalidOperationException("购买收据内容无效");
            return true;
        }

        private static string ReceiptFile(string source) =>
            "receipts/" + SnapshotFiles.Digest(source).TrimEnd('=').Replace('+', '-').Replace('/', '_') + ".txt";
    }

    [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.BuyItem))]
    internal static class SinglePurchase
    {
        private static void Prefix(PlayerStore __instance, GameItem __0, out GameItem __state)
        {
            __state = null;
            try
            {
                if (__0 == DoctorSales.OfferedByDoctor(__instance))
                    __state = __0;
            }
            catch (Exception error) { ModEntry.Warn("识别博士商品失败", error); }
        }

        private static void Postfix(GameItem __state, bool __runOriginal)
        {
            if (__runOriginal)
                DoctorSales.Bought(__state);
        }
    }

    [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.BuyAllItemFromTable))]
    internal static class BatchPurchase
    {
        private static void Prefix(PlayerStore __instance, out GameItem __state)
        {
            __state = null;
            try
            {
                var offer = DoctorSales.OfferedByDoctor(__instance);
                if (offer != null && EmporiumEntry.Instance.backInvinvElement.childItems.Contains(offer))
                    __state = offer;
            }
            catch (Exception error) { ModEntry.Warn("识别博士批量商品失败", error); }
        }

        private static void Postfix(GameItem __state, bool __runOriginal)
        {
            if (__runOriginal)
                DoctorSales.Bought(__state);
        }
    }

    [HarmonyPatch(typeof(NegociationUIManager), nameof(NegociationUIManager.OnWholesaleClick))]
    internal static class WholesalePurchase
    {
        private static void Prefix(out GameItem __state)
        {
            __state = null;
            try
            {
                var store = PlayerStore.Instance;
                if (store != null)
                    __state = DoctorSales.OfferedByDoctor(store);
            }
            catch (Exception error) { ModEntry.Warn("识别博士整批商品失败", error); }
        }

        private static void Postfix(GameItem __state, bool __runOriginal)
        {
            if (__runOriginal)
                DoctorSales.Bought(__state);
        }
    }
}
