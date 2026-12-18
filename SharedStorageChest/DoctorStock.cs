using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace SharedStorageChest;

internal static class DoctorStock
{
    internal static void Stock(List<GameItem> owned)
    {
        var store = PlayerStore.Instance;
        if (owned.Any(item => item.identifier == "deed" && GeneralHelper.IsItemOwned(item)) && store.IsPropertyPaid)
            ModEntry.Set(store, ModEntry.DeedKey, "1");
        if (!CanPurchase(store)) return;

        var entry = EmporiumEntry.Instance;
        if (entry.frontInvinvElement.childItems.Any(SharedChestItem.IsOffer) ||
            entry.backInvinvElement.childItems.Any(SharedChestItem.IsOffer)) return;
        var offer = SharedChestItem.CreateOffer();
        if (store.TryAddDirectSellingItemToTable(offer, false, false, false, 0))
            ModEntry.Log.Log($"Jackson stocked the shared chest in slot {store.saveSlotId}.");
    }

    private static bool CanPurchase(PlayerStore store)
    {
        if (!store.IsPropertyPaid || ModEntry.Get(store, ModEntry.DeedKey) != "1" ||
            !string.IsNullOrEmpty(ModEntry.Get(store, ModEntry.ReceiptKey)) || string.IsNullOrEmpty(store.runID)) return false;
        try
        {
            var ledger = SharedLedger.Read();
            return !ledger.Runs.ContainsKey(store.runID) && ledger.Pending?.Run != store.runID;
        }
        catch (Exception error) { ModEntry.Report("Shared chest sale unavailable: " + error.Message); return false; }
    }

    private static bool IsJackson(PlayerStore store) =>
        store.currentClientInstance?.GetClientBlueprint()?.identifier is "inventor" or "inventorStorage";

    [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.AddDirectSellingItemToTableMiddle))]
    private static class DeedGranted
    {
        private static void Postfix(PlayerStore __instance, GameItem __0)
        {
            if (__instance.IsPropertyPaid && __0?.identifier == "deed" && GeneralHelper.IsItemOwned(__0) &&
                __0.parentInventory == EmporiumEntry.Instance.frontInvinvElement)
                ModEntry.Set(__instance, ModEntry.DeedKey, "1");
        }
    }

    private static void Record(PlayerStore store, GameItem item, long price)
    {
        var receipt = Guid.NewGuid().ToString("N");
        item.ModifyTag(SharedChestItem.ChestTag, tag => tag.SetString(receipt), false);
        item.DisableTag(SharedChestItem.OfferTag, false);
        ModEntry.Set(store, ModEntry.ReceiptKey, receipt);
        ModEntry.Log.Log($"Slot {store.saveSlotId} bought its shared chest for {price}.");
        SharedInventory.Attach(item);
    }

    [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.BuyItem))]
    private static class BuySingle
    {
        private static bool Prefix(PlayerStore __instance, GameItem __0, out long? __state)
        {
            __state = null;
            if (!SharedChestItem.IsOffer(__0)) return true;
            if (!IsJackson(__instance) || !CanPurchase(__instance)) return false;
            long price = __0.GetNegociatedValue();
            if (__instance.playerCash < price) return false;
            __state = price;
            return true;
        }

        private static void Postfix(PlayerStore __instance, GameItem __0, long? __state, bool __runOriginal)
        {
            if (__runOriginal && __state.HasValue && GeneralHelper.IsItemOwned(__0))
                Record(__instance, __0, __state.Value);
        }
    }

    [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.BuyAllItemFromTable))]
    private static class BuyBatch
    {
        private static bool Prefix(PlayerStore __instance)
        {
            var counter = EmporiumEntry.Instance.backInvinvElement.childItems;
            int offers = counter.Count(SharedChestItem.IsOffer);
            if (offers == 0) return true;
            if (offers != 1 || !IsJackson(__instance) || !CanPurchase(__instance)) return false;
            var client = __instance.currentClientInstance.GetClientBlueprint();
            var items = counter.Where(item => !GeneralHelper.IsItemOwned(item)).ToArray();
            if (client.isRegularSellDisable || (client.isMultiBuyDisabled && items.Length > 1) ||
                __instance.playerCash < items.Sum(item => item.GetNegociatedValue())) return false;

            // Rev13's older bulk method repeatedly deducts a running total.
            // Use the same per-item purchases as the original Buy All button.
            for (int i = items.Length - 1; i >= 0; i--) __instance.BuyItem(items[i]);
            return false;
        }
    }
}
