using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace DeepSpaceYGO
{
    public sealed partial class Entry
    {
        private const string LuckyCountKey = "lucky_packs_opened";
        private const string LuckyPendingTierKey = "lucky_pending_tier";
        private const string LuckyPendingFromKey = "lucky_pending_from";
        private const string LuckyRewardConsumedKey = "lucky_reward_consumed";
        private const string LuckyOpenSessionKey = "lucky_open_session";
        internal const int LuckyCardValue = 180;
        // Same scavenger sell rolls as vanilla wire_cutter on both scav stock tables.
        internal const int LuckyCardSellChance = 15;
        private bool luckyLootRegistered;

        internal GameItem ConfigureLuckyCard(GameItem item)
        {
            item.SetStack(1);
            item.mayStackItemFunc = (a, b) => false;
            item.SetShape(new GridShapeBuilder(3, 2).SetDataFill(1).Build());
            if (!string.IsNullOrEmpty(id)) item.SetSprite(id, "lucky_card");
            item.RemoveAllGameItemType();
            item.SetGameItemType(TypeHelper.TOOL);
            item.name = "幸运卡片";
            item.shortDescription = "这张卡两面都是漩涡卡背，是张错印卡，但是有人用它开出了金碎，因此成为了常用的开包工具。";
            item.flavorText = "";
            item.SetValue(LuckyCardValue);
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

            public PackPage(Card[] cards, int maxRank, long totalValue)
            {
                Cards = cards;
                MaxRank = maxRank;
                TotalValue = totalValue;
            }
        }

        internal PackPage MakePackPage(Card[] drawn)
        {
            int maxRank = 0;
            long total = 0;
            if (drawn != null)
            {
                for (int k = 0; k < drawn.Length; k++)
                {
                    var c = drawn[k];
                    if (c == null) continue;
                    int r = CardPool.Rank(c);
                    if (r > maxRank) maxRank = r;
                    total += CardMarketPrice(c);
                }
            }
            return new PackPage(drawn, maxRank, total);
        }

        internal LuckyRewardState LoadLuckyReward()
        {
            if (string.IsNullOrEmpty(id)) return LuckyRewardState.FromSave(0, 0, 0, 1, 0);
            return LuckyRewardState.FromSave(
                ModHelper.GetModDataInt(id, LuckyCountKey, 0),
                ModHelper.GetModDataInt(id, LuckyPendingTierKey, 0),
                ModHelper.GetModDataInt(id, LuckyPendingFromKey, 0),
                ModHelper.GetModDataInt(id, LuckyRewardConsumedKey, 1),
                ModHelper.GetModDataInt(id, LuckyOpenSessionKey, 0));
        }

        private void SaveLuckyReward(LuckyRewardState state)
        {
            if (state == null || string.IsNullOrEmpty(id)) return;
            ModHelper.SetModDataInt(id, LuckyCountKey, state.Opened);
            ModHelper.SetModDataInt(id, LuckyPendingTierKey, state.PendingTier);
            ModHelper.SetModDataInt(id, LuckyPendingFromKey, state.PendingFrom);
            ModHelper.SetModDataInt(id, LuckyRewardConsumedKey, state.Consumed);
            ModHelper.SetModDataInt(id, LuckyOpenSessionKey, state.Session);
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
                    // One pack at a time: pending reward applies only to this opening.
                    var reward = LoadLuckyReward();
                    bool usedReward = reward.ActiveTier > 0;
                    var drawn = DrawLuckyOpening();
                    if (drawn == null || drawn.Length == 0) continue;
                    if (!CanDeliverOpening(drawn)) break;
                    var packDest = destination;
                    if (!DeliverOpening(pack, drawn, ref packDest)) { full = true; break; }
                    if (packDest != null)
                    {
                        destination = packDest;
                        receipt = packDest;
                        depositedCards.AddRange(drawn);
                    }
                    else destination = null;
                    if (usedReward) reward.ConsumeAfterDraw();
                    reward.AfterSuccessfulLuckyPack();
                    SaveLuckyReward(reward);
                    pages.Add(MakePackPage(drawn));
                }
            }
            finally { busy = false; }

            if (pages.Count == 0)
            {
                if (full) Report("空间不足或放置失败，未消耗卡包。");
                return;
            }
            OpeningDelivered(pages.SelectMany(p => p.Cards));
            pages.Sort((a, b) =>
            {
                int cmp = b.MaxRank.CompareTo(a.MaxRank);
                return cmp != 0 ? cmp : b.TotalValue.CompareTo(a.TotalValue);
            });
            playing?.Dispose();
            var show = new TearShow(this, null, null, null, pages, receipt,
                depositedCards.Count > 0 ? depositedCards : null);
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

        private static void TrySellLuckyCard()
        {
            if (Active == null || !Active.enabled || !PlayerStore.HasInstance) return;
            if (RNG.Roll(LuckyCardSellChance))
                PlayerStore.Instance.AddDirectSellingItemToTable(Market.LuckyCard, true, false, false, 0);
        }

        [HarmonyPatch(typeof(StoreClientListSupplier), "AddScavMaterialStock")]
        private static class LuckyCardMaterialStockPatch
        {
            private static void Postfix() => TrySellLuckyCard();
        }

        [HarmonyPatch(typeof(StoreClientList), "AddScavGeneralStock")]
        private static class LuckyCardGeneralStockPatch
        {
            private static void Postfix() => TrySellLuckyCard();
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
                bool release = Input.GetKeyUp(multi.key);
                if (!PassLuckyInput(tool, release || Input.GetKey(multi.key),
                    !release && (owner.busy || owner.BlockingNativePointerDrag() ||
                    (StoreUIManager.Instance != null && StoreUIManager.Instance.hoveringStoreUI)))) return;
                owner.luckyInputFrame = Time.frameCount;
                __result = false;
            }
        }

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
