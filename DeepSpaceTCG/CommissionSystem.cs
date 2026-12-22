using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace DeepSpaceTCG
{
    public sealed partial class Entry
    {
        private const string CommissionIdPrefix = "deep_space_tcg.commission.";
        private static readonly string[] StandardElementTypes = { "草", "火", "水", "雷", "超", "斗", "恶", "钢", "龙", "无" };

        internal CommissionConfigFile commissionConfig = new CommissionConfigFile();
        private List<CommissionRule> commissionRules = new List<CommissionRule>();
        private PremiumPackConfig premiumPackConfig = new PremiumPackConfig();
        private PremiumShopConfig premiumShopConfig = new PremiumShopConfig();

        internal void LoadPremiumConfigs()
        {
            try
            {
                commissionConfig = PremiumConfigLoader.LoadCommissionConfig(id);
                commissionRules = commissionConfig.commissions;
            }
            catch (Exception ex)
            {
                log.Error("LoadCommissionConfig: " + ex.Message);
                commissionConfig = new CommissionConfigFile { commissions = new List<CommissionRule> { new CommissionRule() } };
                commissionRules = commissionConfig.commissions;
            }
            try { premiumPackConfig = PremiumConfigLoader.LoadPremiumPack(id); }
            catch (Exception ex) { log.Error("LoadPremiumPack: " + ex.Message); premiumPackConfig = new PremiumPackConfig(); }
            try { premiumShopConfig = PremiumConfigLoader.LoadPremiumShop(id); }
            catch (Exception ex) { log.Error("LoadPremiumShop: " + ex.Message); premiumShopConfig = new PremiumShopConfig(); }
        }

        internal GameItem ConfigureFoilToken(GameItem item)
        {
            int creditValue = Math.Max(1, premiumShopConfig?.tokenCreditValue ?? 5000);
            item.name = L.Ui("Entry.foilToken");
            item.shortDescription = L.Ui("Entry.foilTokenDesc");
            item.flavorText = L.Ui("Entry.foilTokenFlavor");
            item.SetStack(1);
            item.mayStackItemFunc = (a, b) => false;
            item.SetShape(new GridShapeBuilder(2, 2).SetDataFill(1).Build());
            item.RemoveAllGameItemType();
            item.SetValue(creditValue);
            CommonTooltipHelper.AddUniqueTypeTooltip(item, L.Ui("Entry.foilTokenTag"));
            item.onLoaded = restored =>
            {
                int val = Math.Max(1, premiumShopConfig?.tokenCreditValue ?? 5000);
                restored.SetSprite(id, "foil_token");
                restored.SetShape(new GridShapeBuilder(2, 2).SetDataFill(1).Build());
                restored.RemoveAllGameItemType();
                restored.name = L.Ui("Entry.foilToken");
                restored.shortDescription = L.Ui("Entry.foilTokenDesc");
                restored.flavorText = L.Ui("Entry.foilTokenFlavor");
                restored.SetValue(val);
                CommonTooltipHelper.AddUniqueTypeTooltip(restored, L.Ui("Entry.foilTokenTag"));
            };
            return item;
        }

        internal int CountOwnedFoilTokens()
        {
            if (EmporiumEntry.Instance == null) return 0;
            int total = 0;
            foreach (var it in EmporiumEntry.Instance.GetAllOwnedItems())
                if (it != null && it.identifier == Market.FoilToken)
                    total += Math.Max(1, it.unitCount);
            return total;
        }

        internal static bool IsModCommissionId(string requestId) =>
            !string.IsNullOrEmpty(requestId) && requestId.StartsWith(CommissionIdPrefix, StringComparison.Ordinal);

        private Card FindCardById(string cardId)
        {
            if (string.IsNullOrEmpty(cardId)) return null;
            var found = pool?.Find(cardId);
            if (found != null) return found;
            if (catalog.TryGetValue(Market.Prefix + cardId, out var prefixed) && prefixed != null) return prefixed;
            if (catalog.TryGetValue(cardId, out var direct) && direct != null) return direct;
            return null;
        }

        internal bool TryResolveCommission(string requestId, out CommissionRule rule, out string targetParam)
        {
            rule = null;
            targetParam = string.Empty;
            if (string.IsNullOrEmpty(requestId) || commissionRules == null) return false;

            int at = requestId.IndexOf('@');
            string baseId = at >= 0 ? requestId.Substring(0, at) : requestId;
            string param = at >= 0 ? requestId.Substring(at + 1) : string.Empty;

            CommissionRule matched = null;
            for (int i = 0; i < commissionRules.Count; i++)
            {
                if (commissionRules[i] != null && string.Equals(commissionRules[i].id, baseId, StringComparison.Ordinal))
                {
                    matched = commissionRules[i];
                    break;
                }
            }
            if (matched == null) return false;

            if (string.Equals(matched.mode, "single_card", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrEmpty(param) || FindCardById(param) == null) return false;
            }
            else if (string.Equals(matched.mode, "single_type", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrEmpty(param)) return false;
            }

            rule = matched;
            targetParam = param;
            return true;
        }

        private string FormatCommissionTitle(CommissionRule rule, string targetParam)
        {
            if (string.Equals(rule.mode, "single_card", StringComparison.OrdinalIgnoreCase))
            {
                var c = FindCardById(targetParam);
                string cardName = c != null ? c.DisplayName : targetParam;
                return L.F(rule.titleKey, cardName);
            }
            if (string.Equals(rule.mode, "single_type", StringComparison.OrdinalIgnoreCase))
            {
                string typeKey = "Commission.typeName." + targetParam;
                string typeName = L.Ui(typeKey);
                if (string.IsNullOrEmpty(typeName) || string.Equals(typeName, typeKey, StringComparison.Ordinal))
                    typeName = targetParam;
                return L.F(rule.titleKey, typeName);
            }
            return L.Ui(rule.titleKey);
        }

        private string FormatCommissionDesc(CommissionRule rule, string targetParam)
        {
            if (string.Equals(rule.mode, "single_card", StringComparison.OrdinalIgnoreCase))
            {
                var c = FindCardById(targetParam);
                string cardName = c != null ? c.DisplayName : targetParam;
                return L.F(rule.descKey, cardName, rule.requiredCount, rule.lockedKeepCount);
            }
            if (string.Equals(rule.mode, "single_type", StringComparison.OrdinalIgnoreCase))
            {
                string typeKey = "Commission.typeName." + targetParam;
                string typeName = L.Ui(typeKey);
                if (string.IsNullOrEmpty(typeName) || string.Equals(typeName, typeKey, StringComparison.Ordinal))
                    typeName = targetParam;
                return L.F(rule.descKey, typeName, rule.requiredCount, rule.lockedKeepCount);
            }
            return L.Ui(rule.descKey);
        }

        private string FormatCommissionProgress(CommissionRule rule, string targetParam, int avail)
        {
            if (string.Equals(rule.mode, "single_card", StringComparison.OrdinalIgnoreCase))
            {
                var c = FindCardById(targetParam);
                string cardName = c != null ? c.DisplayName : targetParam;
                return L.F(rule.progressKey, cardName, avail, rule.requiredCount);
            }
            if (string.Equals(rule.mode, "single_type", StringComparison.OrdinalIgnoreCase))
            {
                string typeKey = "Commission.typeName." + targetParam;
                string typeName = L.Ui(typeKey);
                if (string.IsNullOrEmpty(typeName) || string.Equals(typeName, typeKey, StringComparison.Ordinal))
                    typeName = targetParam;
                return L.F(rule.progressKey, typeName, avail, rule.requiredCount);
            }
            return L.F(string.IsNullOrEmpty(rule.progressKey) ? "Commission.progress" : rule.progressKey, avail, rule.requiredCount);
        }

        private static bool MatchesCommissionCard(CommissionRule rule, string targetParam, Card card)
        {
            if (rule == null || card == null || !rule.MatchesRarity(card.Rarity)) return false;
            if (string.Equals(rule.mode, "single_card", StringComparison.OrdinalIgnoreCase))
                return string.Equals(card.Id, targetParam, StringComparison.Ordinal);
            if (string.Equals(rule.mode, "single_type", StringComparison.OrdinalIgnoreCase))
                return string.Equals(card.Type, targetParam, StringComparison.Ordinal);
            return true;
        }

        internal void SyncExistingCommissions()
        {
            if (!enabled || !PlayerStore.HasInstance || PlayerStore.Instance.storeRequests == null) return;
            var list = PlayerStore.Instance.storeRequests;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var req = list[i];
                if (req == null || !IsModCommissionId(req.id)) continue;
                if (!TryResolveCommission(req.id, out var rule, out var targetParam) || !rule.enabled)
                {
                    list.RemoveAt(i);
                    continue;
                }
                if (req.duration >= 100)
                {
                    int maxD = rule.maxDays > 0 ? rule.maxDays : (commissionConfig?.maxDays ?? 3);
                    req.duration = Math.Max(1, maxD);
                }
                req.title = FormatCommissionTitle(rule, targetParam);
                req.description = FormatCommissionDesc(rule, targetParam);
                req.requesterName = L.Ui(rule.requesterKey);
                req.requiredItemCount = rule.requiredCount;
                req.requestedItem = FormatCommissionProgress(rule, targetParam, CountDeliverableCards(rule, targetParam));
            }
        }

        private int commissionExpiredOnDay = -1;

        internal void MarkExpiringCommissions()
        {
            if (!enabled || !PlayerStore.HasInstance || PlayerStore.Instance?.storeRequests == null) return;
            int today = StoreStation.GetDayCounter();
            var list = PlayerStore.Instance.storeRequests;
            for (int i = 0; i < list.Count; i++)
            {
                var r = list[i];
                if (r != null && IsModCommissionId(r.id) && r.duration <= 1)
                {
                    commissionExpiredOnDay = today;
                    log.Log($"市场委托到期移除（Day {today}）：{r.id}，当天不再重刷，次日起恢复 20% 判定");
                    break;
                }
            }
        }

        internal void RollDailyCommissions()
        {
            SyncExistingCommissions();
            if (!enabled || !PlayerStore.HasInstance || PlayerStore.Instance == null || PlayerStore.Instance.storeRequests == null) return;
            if (!NetworkUpgrade.IsMarketplaceRequestsUnlocked()) return;

            int today = StoreStation.GetDayCounter();
            if (commissionExpiredOnDay == today)
                return;

            if (PlayerStore.Instance.storeRequests.Exists(r => r != null && IsModCommissionId(r.id)))
                return;

            var enabledRules = new List<CommissionRule>();
            if (commissionRules != null)
            {
                for (int i = 0; i < commissionRules.Count; i++)
                {
                    var r = commissionRules[i];
                    if (r != null && r.enabled) enabledRules.Add(r);
                }
            }
            if (enabledRules.Count == 0) return;

            double chance = commissionConfig != null ? commissionConfig.dailyChance : 0.2;
            double roll = random.NextDouble();
            if (chance <= 0 || roll > chance)
            {
                log.Log($"市场委托每日判定（Day {today}）：未命中（roll={roll:F3} > chance={chance:F2}）");
                return;
            }

            var rule = enabledRules[random.Next(enabledRules.Count)];
            string targetParam = string.Empty;
            string reqId = rule.id;

            if (string.Equals(rule.mode, "single_card", StringComparison.OrdinalIgnoreCase))
            {
                var candidates = new List<Card>();
                if (pool != null)
                {
                    foreach (var c in pool.Cards)
                        if (c != null && rule.MatchesRarity(c.Rarity)) candidates.Add(c);
                }
                else
                {
                    foreach (var c in catalog.Values)
                        if (c != null && rule.MatchesRarity(c.Rarity)) candidates.Add(c);
                }
                if (candidates.Count == 0) return;
                var pickedCard = candidates[random.Next(candidates.Count)];
                targetParam = pickedCard.Id;
                reqId = $"{rule.id}@{pickedCard.Id}";
            }
            else if (string.Equals(rule.mode, "single_type", StringComparison.OrdinalIgnoreCase))
            {
                var availableTypes = new HashSet<string>(StringComparer.Ordinal);
                IEnumerable<Card> allCards = pool != null ? (IEnumerable<Card>)pool.Cards : catalog.Values;
                foreach (var c in allCards)
                {
                    if (c != null && !string.IsNullOrEmpty(c.Type) && rule.MatchesRarity(c.Rarity))
                        availableTypes.Add(c.Type);
                }
                var validTypes = new List<string>();
                for (int i = 0; i < StandardElementTypes.Length; i++)
                {
                    if (availableTypes.Contains(StandardElementTypes[i]))
                        validTypes.Add(StandardElementTypes[i]);
                }
                string pickedType = validTypes.Count > 0
                    ? validTypes[random.Next(validTypes.Count)]
                    : StandardElementTypes[random.Next(StandardElementTypes.Length)];
                targetParam = pickedType;
                reqId = $"{rule.id}@{pickedType}";
            }

            int minD = rule.minDays > 0 ? rule.minDays : (commissionConfig?.minDays ?? 3);
            int maxD = Math.Max(minD, rule.maxDays > 0 ? rule.maxDays : (commissionConfig?.maxDays ?? 3));
            int days = minD == maxD ? minD : random.Next(minD, maxD + 1);

            var req = new StoreRequest
            {
                id = reqId,
                title = FormatCommissionTitle(rule, targetParam),
                description = FormatCommissionDesc(rule, targetParam),
                factionId = "",
                requesterName = L.Ui(rule.requesterKey),
                requestedItem = FormatCommissionProgress(rule, targetParam, CountDeliverableCards(rule, targetParam)),
                useCustomItemName = true,
                duration = days,
                requiredItem = Market.FoilToken,
                requiredItemCount = rule.requiredCount,
                creditReward = 0,
                reputationReward = 0,
                isUnique = false
            };
            StoreRequest.ActivateRequest(req, false);
            log.Log($"市场委托每日判定（Day {today}）：命中（roll={roll:F3} <= {chance:F2}），已激活 {req.id}（{req.title}，持续 {days} 天）");
        }

        private sealed class CardDeliverBucket
        {
            public Card Card;
            public bool Locked;
            public int BinderCount;
            public readonly List<GameItem> EntityItems = new List<GameItem>();
            public int TotalCount => BinderCount + EntityItems.Sum(x => Math.Max(1, x.unitCount));
            public int Deliverable(int keepLocked) => Locked ? Math.Max(0, TotalCount - keepLocked) : TotalCount;
        }

        private List<CardDeliverBucket> CollectDeliverableBuckets(CommissionRule rule, string targetParam)
        {
            var map = new Dictionary<string, CardDeliverBucket>(StringComparer.Ordinal);
            if (pool == null || rule == null) return new List<CardDeliverBucket>();

            foreach (var kv in album.Stored)
            {
                if (kv.Value <= 0) continue;
                var card = pool.Find(kv.Key);
                if (!MatchesCommissionCard(rule, targetParam, card)) continue;
                map[card.Id] = new CardDeliverBucket
                {
                    Card = card,
                    Locked = album.IsLocked(card.Id),
                    BinderCount = kv.Value
                };
            }

            var emp = EmporiumEntry.Instance;
            if (emp != null)
            {
                foreach (var it in emp.GetAllOwnedItems().Distinct())
                {
                    if (it == null || string.IsNullOrEmpty(it.identifier) || !it.MayRemove()) continue;
                    if (!catalog.TryGetValue(it.identifier, out var card) || card == null) continue;
                    if (!MatchesCommissionCard(rule, targetParam, card)) continue;
                    if (!map.TryGetValue(card.Id, out var b))
                    {
                        b = new CardDeliverBucket { Card = card, Locked = album.IsLocked(card.Id) };
                        map[card.Id] = b;
                    }
                    b.EntityItems.Add(it);
                }
            }
            return map.Values.ToList();
        }

        internal int CountDeliverableCards(CommissionRule rule, string targetParam)
        {
            if (rule == null) return 0;
            int sum = 0;
            foreach (var b in CollectDeliverableBuckets(rule, targetParam))
                sum += b.Deliverable(rule.lockedKeepCount);
            return sum;
        }

        internal bool ConsumeCommissionCards(CommissionRule rule, string targetParam)
        {
            if (!enabled || rule == null) return false;
            var buckets = CollectDeliverableBuckets(rule, targetParam)
                .Where(b => b.Deliverable(rule.lockedKeepCount) > 0)
                .OrderBy(b => b.Locked ? 1 : 0)
                .ThenByDescending(b => b.Deliverable(rule.lockedKeepCount))
                .ThenBy(b => b.Card.BasePrice)
                .ToList();

            int avail = buckets.Sum(b => b.Deliverable(rule.lockedKeepCount));
            if (avail < rule.requiredCount) return false;

            int remaining = rule.requiredCount;
            bool binderChanged = false;
            foreach (var b in buckets)
            {
                if (remaining <= 0) break;
                int canTake = Math.Min(remaining, b.Deliverable(rule.lockedKeepCount));
                if (canTake <= 0) continue;

                int keep = b.Locked ? rule.lockedKeepCount : 0;
                int entityTotal = b.EntityItems.Sum(x => Math.Max(1, x.unitCount));
                int maxFromBinder = Math.Max(0, b.BinderCount - Math.Max(0, keep - entityTotal));
                int takeBinder = Math.Min(canTake, maxFromBinder);
                if (takeBinder > 0)
                {
                    int actual = album.TakeStored(b.Card.Id, takeBinder);
                    canTake -= actual;
                    remaining -= actual;
                    if (actual > 0) binderChanged = true;
                }

                for (int i = 0; i < b.EntityItems.Count && canTake > 0; i++)
                {
                    var it = b.EntityItems[i];
                    if (it == null) continue;
                    int u = Math.Max(1, it.unitCount);
                    if (u <= canTake)
                    {
                        it.Destroy();
                        canTake -= u;
                        remaining -= u;
                    }
                }
            }

            if (binderChanged) SaveAlbumState();
            log.Log($"[DeepSpaceTCG] 市场委托 {rule.id} 已扣除 {rule.requiredCount - remaining} 张平卡");
            return true;
        }

        private static bool PlaceRewardOnBackCounter(string key, List<GameItem> staged)
        {
            var counter = EmporiumEntry.Instance?.backInvinvElement;
            if (counter == null || counter.IsInsertLocked() || !counter.HasFreeCell()) return false;
            var item = ModHelper.SpawnItem(key);
            if (item == null) return false;
            if (item.identifier != key)
            {
                item.Destroy();
                return false;
            }
            ModHelper.SetItemOwnerShip(item, true);
            ModHelper.MoveItemToBackCounter(item);
            if (item.parentInventory == counter && counter.childItems != null && counter.childItems.Contains(item))
            {
                staged.Add(item);
                return true;
            }
            if (item.parentInventory == null) item.Destroy();
            return false;
        }

        internal void DispenseCommissionReward(CommissionRule rule)
        {
            if (!enabled || rule == null) return;
            int granted = 0;
            var staged = new List<GameItem>();
            for (int i = 0; i < rule.rewardTokenCount; i++)
            {
                if (PlaceRewardOnBackCounter(Market.FoilToken, staged) ||
                    PlaceOwned(Market.FoilToken, true, staged) ||
                    PlaceOwned(Market.FoilToken, false, staged))
                    granted++;
                else if (PlayerStore.HasInstance)
                {
                    PlayerStore.Instance.AddDirectSellingItemToTable(Market.FoilToken);
                    granted++;
                }
            }

            if (CustomUIManager.Instance != null && CustomUIManager.Instance.IsOpen(AlbumId)) ShowAlbum();
            RefreshCommissionUI();
            log.Log($"[DeepSpaceTCG] 市场委托 {rule.id} 已发放 {granted} 枚宝可币（当前持有：{CountOwnedFoilTokens()}）");
        }

        internal void RefreshCommissionUI()
        {
            try
            {
                var elements = UnityEngine.Object.FindObjectsOfType<StoreRequestElement>();
                if (elements == null) return;
                foreach (var el in elements)
                {
                    if (el == null || el.storeRequest == null) continue;
                    if (TryResolveCommission(el.storeRequest.id, out var rule, out var targetParam))
                        ApplyCommissionElementUI(el, rule, targetParam);
                }
            }
            catch { }
        }

        internal void ApplyCommissionElementUI(StoreRequestElement el, CommissionRule rule, string targetParam)
        {
            if (el == null || rule == null) return;
            int avail = CountDeliverableCards(rule, targetParam);
            if (el.faction != null)
                el.faction.text = L.Ui(rule.requesterKey);
            if (el.requestedItem != null)
                el.requestedItem.text = FormatCommissionProgress(rule, targetParam, avail);
            if (el.reward != null)
                el.reward.text = L.F("Commission.reward", rule.rewardTokenCount);
            if (el.acceptButton != null)
                el.acceptButton.interactable = avail >= rule.requiredCount;
        }
    }

    [HarmonyPatch(typeof(StoreRequest), nameof(StoreRequest.CanFillRequest))]
    internal static class CommissionCanFillPatch
    {
        private static bool Prefix(StoreRequest __instance, ref bool __result)
        {
            var entry = Entry.Active;
            if (entry == null || __instance == null) return true;
            if (!entry.TryResolveCommission(__instance.id, out var rule, out var targetParam)) return true;
            __result = entry.CountDeliverableCards(rule, targetParam) >= rule.requiredCount;
            return false;
        }
    }

    [HarmonyPatch(typeof(StoreRequest), nameof(StoreRequest.FillRequest))]
    internal static class CommissionFillPatch
    {
        private static bool Prefix(StoreRequest __instance)
        {
            var entry = Entry.Active;
            if (entry == null || __instance == null) return true;
            if (!entry.TryResolveCommission(__instance.id, out var rule, out var targetParam)) return true;
            if (entry.ConsumeCommissionCards(rule, targetParam))
            {
                __instance.DispenseReward();
                if (PlayerStore.HasInstance)
                    PlayerStore.Instance.storeRequests?.Remove(__instance);
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(StoreRequest), nameof(StoreRequest.DispenseReward))]
    internal static class CommissionDispenseRewardPatch
    {
        private static bool Prefix(StoreRequest __instance)
        {
            var entry = Entry.Active;
            if (entry == null || __instance == null) return true;
            if (!entry.TryResolveCommission(__instance.id, out var rule, out _)) return true;
            if (!string.IsNullOrEmpty(__instance.factionId) && __instance.reputationReward != 0)
                StoreReputation.ModReputation(__instance.factionId, __instance.reputationReward, false);
            entry.DispenseCommissionReward(rule);
            return false;
        }
    }

    [HarmonyPatch(typeof(StoreStation), nameof(StoreStation.HandleStoreRequests))]
    internal static class CommissionHandleStoreRequestsPatch
    {
        private static void Prefix()
        {
            Entry.Active?.MarkExpiringCommissions();
        }
    }

    [HarmonyPatch(typeof(StoreRequest), nameof(StoreRequest.StartDay))]
    internal static class CommissionStartDayPatch
    {
        private static void Postfix()
        {
            Entry.Active?.RollDailyCommissions();
        }
    }

    [HarmonyPatch(typeof(StoreRequestElement), nameof(StoreRequestElement.Init))]
    internal static class CommissionElementInitPatch
    {
        private static void Postfix(StoreRequestElement __instance, StoreRequest __0)
        {
            var entry = Entry.Active;
            if (entry == null || __instance == null || __0 == null) return;
            if (entry.TryResolveCommission(__0.id, out var rule, out var targetParam))
                entry.ApplyCommissionElementUI(__instance, rule, targetParam);
        }
    }
}
