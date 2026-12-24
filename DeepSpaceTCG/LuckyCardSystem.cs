using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace DeepSpaceTCG
{
    public sealed partial class Entry
    {
        private const string LuckyCountKey = "lucky_packs_opened";
        private bool luckyLootRegistered;

        internal GameItem ConfigureLuckyCard(GameItem item)
        {
            item.SetStack(1);
            item.mayStackItemFunc = (a, b) => false;
            item.SetShape(new GridShapeBuilder(3, 2).SetDataFill(1).Build());
            item.SetSprite(id, "lucky_card");
            item.SetGameItemType("TOOL");
            item.name = L.Ui("Entry.luckyCard");
            item.shortDescription = L.Ui("Entry.luckyCardDesc");
            item.flavorText = L.Ui("Entry.luckyCardFlavor");
            item.SetValue(180);
            item.maySelectSlotItemFunc = (it, inv, slot) => true;
            item.canSelectSlotItemFunc = (it, inv, slot) =>
                enabled && GeneralHelper.IsItemEffectivelyOwned(it);
            item.mayThisTargetItemFunc = (tool, target) => IsPackItem(target);
            item.canThisTargetItemFunc = (tool, target) => CanOpen(target);
            item.onThisTargetItemFunc = (tool, target) => QuickOpenPacks(new[] { target });
            item.onLoaded = restored =>
            {
                if (restored != null) ConfigureLuckyCard(restored);
            };
            return item;
        }

        internal void RegisterLuckyCardLoot()
        {
            if (luckyLootRegistered || string.IsNullOrEmpty(id)) return;
            try
            {
                LootRegistry.AddEntry(id, TableMaster.toolTable, Market.LuckyCard, 1f);
                luckyLootRegistered = true;
            }
            catch (Exception ex)
            {
                log?.Warning("LuckyCard loot register deferred: " + ex.Message);
            }
        }

        internal bool IsLuckyCardEquipped()
        {
            if (!enabled) return false;
            var sel = ItemSelectHandler.current;
            if (sel == null || !sel.IsEquipped) return false;
            var eq = sel.GetEquippedItem();
            return eq != null && eq.identifier == Market.LuckyCard;
        }

        internal int CardMarketPrice(Card c) =>
            c == null ? 0 : market.Price(c, market.Premium(league.StatusOf(c, pool)));

        internal sealed class PackPage
        {
            public readonly Card[] Cards;
            public readonly int MaxRank;
            public readonly long TotalValue;

            public readonly bool Premium;

            public PackPage(Card[] cards, int maxRank, long totalValue, bool premium)
            {
                Cards = cards;
                MaxRank = maxRank;
                TotalValue = totalValue;
                Premium = premium;
            }
        }

        internal void QuickOpenPacks(IList<GameItem> packs)
        {
            if (!enabled || busy || playing != null || packs == null || packs.Count == 0) return;
            var destination = OpeningBook();
            BinderStorage receipt = null;
            var depositedCards = new List<Card>();
            bool full = false;
            busy = true;
            var pages = new List<PackPage>(packs.Count);
            try
            {
                for (int i = 0; i < packs.Count; i++)
                {
                    var pack = packs[i];
                    if (!Eligible(pack)) continue;
                    var drawn = DrawOpening(pack);
                    if (drawn == null || drawn.Length == 0) continue;
                    bool premium = pack.identifier == Market.PremiumPack;
                    var packDest = destination;
                    if (!DeliverOpening(pack, drawn, ref packDest)) { full = true; break; }
                    if (packDest != null)
                    {
                        destination = packDest;
                        receipt = packDest;
                        depositedCards.AddRange(drawn);
                    }
                    else
                    {
                        destination = null;
                    }
                    int maxRank = 0;
                    long total = 0;
                    for (int k = 0; k < drawn.Length; k++)
                    {
                        var c = drawn[k];
                        if (c == null) continue;
                        int r = CardPool.Rank(c);
                        if (r > maxRank) maxRank = r;
                        total += CardMarketPrice(c);
                    }
                    pages.Add(new PackPage(drawn, maxRank, total, premium));
                }
            }
            finally { busy = false; }

            if (pages.Count == 0)
            {
                if (full) Report(L.Ui("Interaction.full"));
                return;
            }
            OpeningDelivered(pages.SelectMany(p=>p.Cards));
            pages.Sort((a, b) =>
            {
                int cmp = b.MaxRank.CompareTo(a.MaxRank);
                return cmp != 0 ? cmp : b.TotalValue.CompareTo(a.TotalValue);
            });
            playing?.Dispose();
            int previous = ModHelper.GetModDataInt(id, LuckyCountKey, 0);
            int opened = (int)Math.Min(int.MaxValue, (long)previous + pages.Count);
            ModHelper.SetModDataInt(id, LuckyCountKey, opened);
            var show = new TearShow(this, null, null, null, pages, receipt, depositedCards.Count > 0 ? depositedCards : null);
            if (show.Closed) return;
            playing = show;
            show.Show();
        }

        [HarmonyPatch(typeof(TableMaster), "Start")]
        private static class LuckyCardLootTablePatch
        {
            private static void Postfix()
            {
                if (Active == null) return;
                Active.luckyLootRegistered = false;
                Active.RegisterLuckyCardLoot();
            }
        }

        [HarmonyPatch(typeof(StoreClientListSupplier), "AddScavMaterialStock")]
        private static class LuckyCardSupplierStockPatch
        {
            private static void Postfix()
            {
                if (Active == null || !Active.enabled || !PlayerStore.HasInstance) return;
                if (RNG.Roll(30))
                    PlayerStore.Instance.AddDirectSellingItemToTable(Market.LuckyCard, true, false, false, 0);
            }
        }

        private int luckyInputFrame = -1;

        internal static bool PassLuckyInput(GameItem equipped, bool primary, bool blocked) =>
            equipped?.identifier == Market.LuckyCard && primary && !blocked;

        // InputActionManager stops at the first true UpdateUpdate result.
        // Keep native targeting first, then allow the native band handler to see the same gesture.
        [HarmonyPatch(typeof(ItemSelectHandler), "OnEventUpdate")]
        private static class LuckyBandInput
        {
            private static void Postfix(ItemSelectHandler __instance, ref bool __result)
            {
                var owner = Active;
                if (!__result || owner == null || !owner.enabled || __instance != ItemSelectHandler.current) return;
                var tool = __instance.GetEquippedItem();
                var multi = ItemMultiSelectHandler.current;
                if (tool?.identifier != Market.LuckyCard || multi == null || !multi.enabled) return;
                // Let an in-progress band receive its release even when the pointer has left the grid.
                bool release = Input.GetKeyUp(multi.key);
                if (!PassLuckyInput(tool, release || Input.GetKey(multi.key),
                    !release && (owner.busy || owner.BlockingNativePointerDrag() ||
                    (StoreUIManager.Instance != null && StoreUIManager.Instance.hoveringStoreUI)))) return;
                owner.luckyInputFrame = Time.frameCount;
                __result = false;
            }
        }

        // Do not pass an equipped tool click on to ordinary pickup/drag handlers.
        [HarmonyPatch(typeof(ItemMultiSelectHandler), "OnEventUpdate")]
        private static class EndLuckyInput
        {
            private static void Postfix(ref bool __result)
            {
                if (!__result && Active != null && Active.luckyInputFrame == Time.frameCount &&
                    Active.IsLuckyCardEquipped()) __result = true;
            }
        }

        [HarmonyPatch(typeof(ItemMultiSelectHandler), "FinalizeBand")]
        private static class OpenBandPacks
        {
            private static void Postfix(ItemMultiSelectHandler __instance, List<GameItemElement> ___selectedItems)
            {
                var owner = Active;
                if (owner == null || !owner.IsLuckyCardEquipped() ||
                    !GeneralHelper.IsItemEffectivelyOwned(ItemSelectHandler.current.GetEquippedItem())) return;
                var packs = ___selectedItems.Cast<GameItem>().Where(IsPackItem).Where(owner.CanOpen).Distinct().ToList();
                __instance.Cancel();
                if (packs.Count > 0) owner.QuickOpenPacks(packs);
            }
        }
    }
}
