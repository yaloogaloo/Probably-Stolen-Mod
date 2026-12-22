using System;
using System.Collections.Generic;
using HarmonyLib;

namespace DeepSpaceTCG
{
    public sealed partial class Entry
    {
        internal const string PremiumMerchantFavorId = "deep_space_tcg.unlock_premium_merchant";
        internal const string PremiumMerchantServiceId = "deep_space_tcg.service.premium_merchant";
        internal const string PremiumMerchantClientId = "deep_space_tcg.premium_merchant";
        private const string ServiceNameKey = "deep_space_tcg.service.premium_merchant.name";
        private const string ServiceDescKey = "deep_space_tcg.service.premium_merchant.desc";
        private const string ServiceTooltipKey = "deep_space_tcg.service.premium_merchant.tooltip";

        private bool premiumFavorRegistered;
        private int premiumMerchantRemainingStock;
        private int premiumMerchantPendingTrade;
        private bool syncingPremiumCounter;

        internal void RegisterPremiumMerchantFavor()
        {
            if (!PlayerStore.HasInstance) return;
            try
            {
                int favorCost = premiumShopConfig?.favorCost > 0 ? premiumShopConfig.favorCost : 500;
                Func<string> title = () => L.Ui("PremiumMerchant.favorTitle");
                Func<string> desc = () => L.Ui("PremiumMerchant.favorDesc");
                Func<string> bought = () => L.Ui("PremiumMerchant.favorBought");

                var def = new NetworkUpgrade(PremiumMerchantFavorId)
                {
                    tab = NetworkUpgrade.DEFAULT_TAB,
                    subtitle = "Favor",
                    cost = favorCost,
                    state = 1,
                    isRepeatable = false,
                    recommended = true,
                    iconKey = NetworkUpgrade.ENDORSEMENT1,
                    source = id,
                    titleProvider = title,
                    descriptionProvider = desc,
                    alreadyBoughtProvider = bought
                };

                if (!premiumFavorRegistered)
                {
                    NetworkUpgrade.RegisterModUpgrade(def, OnPremiumMerchantFavorUnlocked);
                    premiumFavorRegistered = true;
                }

                var dict = PlayerStore.Instance.networkUpgrade;
                if (dict != null)
                {
                    if (!dict.TryGetValue(PremiumMerchantFavorId, out var rt) || rt == null)
                    {
                        dict[PremiumMerchantFavorId] = def.CopyForRuntime();
                    }
                    else
                    {
                        if (rt.state == 0) rt.state = 1;
                        rt.tab = NetworkUpgrade.DEFAULT_TAB;
                        rt.subtitle = "Favor";
                        rt.subtitleProvider = null;
                        rt.cost = favorCost;
                        rt.recommended = true;
                        rt.iconKey = NetworkUpgrade.ENDORSEMENT1;
                        rt.source = id;
                        rt.titleProvider = title;
                        rt.descriptionProvider = desc;
                        rt.alreadyBoughtProvider = bought;
                    }
                }
            }
            catch (Exception ex)
            {
                log.Error("RegisterPremiumMerchantFavor failed: " + ex.Message);
            }
        }

        private void OnPremiumMerchantFavorUnlocked()
        {
            EnsurePremiumMerchantService(forceUnlock: true);
        }

        internal void EnsurePremiumMerchantService(bool forceUnlock = false)
        {
            if (!PlayerStore.HasInstance || PlayerStore.Instance.storeService == null) return;
            bool unlocked = forceUnlock || NetworkUpgrade.IsUnlocked(PremiumMerchantFavorId);
            int svcCost = premiumShopConfig?.serviceCost > 0 ? premiumShopConfig.serviceCost : 500;
            int svcCd = premiumShopConfig?.serviceCooldown > 0 ? premiumShopConfig.serviceCooldown : 3;

            var list = PlayerStore.Instance.storeService;
            var svc = list.Find(s => s != null && s.id == PremiumMerchantServiceId);
            if (svc == null)
            {
                svc = new StoreService
                {
                    id = PremiumMerchantServiceId,
                    displayName = L.Ui("PremiumMerchant.serviceName"),
                    description = L.Ui("PremiumMerchant.serviceTooltip"),
                    tooltip = ServiceTooltipKey,
                    cost = svcCost,
                    unlocked = unlocked,
                    introduced = unlocked,
                    isUsing = false,
                    totalCooldown = svcCd,
                    currentCooldown = 0,
                    isMandatory = false
                };
                list.Add(svc);
            }
            else
            {
                svc.displayName = L.Ui("PremiumMerchant.serviceName");
                svc.description = L.Ui("PremiumMerchant.serviceTooltip");
                svc.tooltip = ServiceTooltipKey;
                svc.cost = svcCost;
                svc.totalCooldown = svcCd;
                if (unlocked)
                {
                    svc.unlocked = true;
                    svc.introduced = true;
                }
            }
        }

        internal StoreClient CreatePremiumMerchant()
        {
            int stock = premiumShopConfig?.stockPerVisit > 0 ? premiumShopConfig.stockPerVisit : 5;
            premiumMerchantRemainingStock = stock;
            premiumMerchantPendingTrade = 0;

            var client = new StoreClient
            {
                identifier = PremiumMerchantClientId,
                sourceModId = id,
                displayName = L.Ui("PremiumMerchant.name"),
                clientIntent = StoreClient.ClientIntent.BARTER,
                dismissable = true,
                arrestable = false,
                nonShootable = true,
                clientCash = 0
            };
            client.SetClientBudget(0);
            client.possibleSprites = new List<string> { "client_merchant", "client_rich_01", "client_collector" };
            client.AddBasicDialog();
            client.mainDialogue = new Dialogue()
                .SetText(client.displayName, L.F("PremiumMerchant.greeting", stock))
                .SetEndAction(() => client.barterOffer?.InstanciateOffer());
            client.repeatDialogue = new Dialogue()
                .SetText(client.displayName, L.F("PremiumMerchant.barterBody", stock));
            client.acceptDealDialogue = new Dialogue()
                .SetText(client.displayName, L.Ui("PremiumMerchant.accept"));
            client.allDoneDialogue = new Dialogue()
                .SetText(client.displayName, L.Ui("PremiumMerchant.soldOut"))
                .SetEndAction(() => DialogUIManager.Instance?.CurrentClientLeave(1f));

            var offer = new BarterOffer
            {
                ownerClient = client,
                barterTextBody = L.F("PremiumMerchant.barterBody", stock),
                acceptedResponse = L.Ui("PremiumMerchant.accept"),
                deniedResponse = L.Ui("PremiumMerchant.reject"),
                onInstance = () => SyncPremiumMerchantFrontPacks(1),
                getBarterResult = () => EvaluatePremiumMerchantBarter()
            };

            client.SetBarterOffer(offer);
            client.CompleteClientCreation(false);
            return client;
        }

        internal static bool IsActivePremiumMerchant(PlayerStore store, out StoreClient client)
        {
            client = null;
            if (store == null || store.currentClientInstance == null) return false;
            client = store.currentClientInstance.GetClientBlueprint();
            return client != null && client.identifier == PremiumMerchantClientId;
        }

        private string ResolvePremiumOfferItemId()
        {
            var items = premiumShopConfig?.items;
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                    if (items[i] != null && !string.IsNullOrEmpty(items[i].itemId))
                        return items[i].itemId;
            }
            return Market.PremiumPack;
        }

        private void InspectBackCounterForPremiumMerchant(out int tokenCount, out bool hasInvalidItem)
        {
            tokenCount = 0;
            hasInvalidItem = false;
            var back = EmporiumEntry.Instance?.backInvinvElement;
            if (back == null || back.childItems == null) return;
            for (int i = 0; i < back.childItems.Count; i++)
            {
                var it = back.childItems[i];
                if (it == null) continue;
                if (it.identifier == Market.FoilToken)
                    tokenCount += Math.Max(1, it.unitCount);
                else
                    hasInvalidItem = true;
            }
        }

        internal void SyncPremiumMerchantFrontPacks(int desiredCount)
        {
            if (syncingPremiumCounter || !PlayerStore.HasInstance || EmporiumEntry.Instance == null) return;
            var front = EmporiumEntry.Instance.frontInvinvElement;
            if (front == null || front.childItems == null) return;

            syncingPremiumCounter = true;
            try
            {
                string rewardId = ResolvePremiumOfferItemId();
                var packs = new List<GameItem>();
                for (int i = 0; i < front.childItems.Count; i++)
                {
                    var it = front.childItems[i];
                    if (it == null) continue;
                    if (it.identifier == rewardId)
                        packs.Add(it);
                }

                int target = Math.Max(0, desiredCount);
                for (int i = packs.Count - 1; i >= target; i--)
                    packs[i].Destroy();
                for (int i = packs.Count; i < target; i++)
                    PlayerStore.Instance.AddDirectSellingItemToTable(rewardId);
            }
            finally
            {
                syncingPremiumCounter = false;
            }
        }

        private void ClearPremiumMerchantFrontTokens()
        {
            var front = EmporiumEntry.Instance?.frontInvinvElement;
            if (front == null || front.childItems == null) return;
            var toDestroy = new List<GameItem>();
            for (int i = 0; i < front.childItems.Count; i++)
            {
                var it = front.childItems[i];
                if (it != null && it.identifier == Market.FoilToken)
                    toDestroy.Add(it);
            }
            for (int i = 0; i < toDestroy.Count; i++)
                toDestroy[i].Destroy();
        }

        internal BarterResult EvaluatePremiumMerchantBarter()
        {
            InspectBackCounterForPremiumMerchant(out int tokenCount, out bool hasInvalid);
            if (premiumMerchantRemainingStock <= 0)
            {
                SyncPremiumMerchantFrontPacks(0);
                return new BarterResult { isAccepted = false, response = L.Ui("PremiumMerchant.soldOut") };
            }
            if (hasInvalid)
            {
                SyncPremiumMerchantFrontPacks(1);
                return new BarterResult { isAccepted = false, response = L.Ui("PremiumMerchant.onlyToken") };
            }
            if (tokenCount <= 0)
            {
                SyncPremiumMerchantFrontPacks(1);
                return new BarterResult { isAccepted = false, response = L.Ui("PremiumMerchant.needToken") };
            }
            if (tokenCount > premiumMerchantRemainingStock)
            {
                SyncPremiumMerchantFrontPacks(premiumMerchantRemainingStock);
                return new BarterResult { isAccepted = false, response = L.F("PremiumMerchant.overStock", premiumMerchantRemainingStock) };
            }
            SyncPremiumMerchantFrontPacks(tokenCount);
            return new BarterResult { isAccepted = true, response = L.F("PremiumMerchant.readyTrade", tokenCount) };
        }

        internal void OnPremiumMerchantItemPlaced(PlayerStore store)
        {
            if (!IsActivePremiumMerchant(store, out var client) || client.isBusinessComplete) return;
            EvaluatePremiumMerchantBarter();
            try { NegociationUIManager.Instance?.UpdateUI(); } catch { }
        }

        internal void OnPremiumMerchantBeforeAcceptBarter(PlayerStore store)
        {
            premiumMerchantPendingTrade = 0;
            if (!IsActivePremiumMerchant(store, out var client)) return;
            InspectBackCounterForPremiumMerchant(out int tokenCount, out bool hasInvalid);
            if (hasInvalid || tokenCount <= 0 || tokenCount > premiumMerchantRemainingStock) return;

            premiumMerchantPendingTrade = tokenCount;
            SyncPremiumMerchantFrontPacks(tokenCount);

            int after = Math.Max(0, premiumMerchantRemainingStock - tokenCount);
            if (after > 0)
            {
                client.acceptDealDialogue = new Dialogue()
                    .SetText(client.displayName, L.F("PremiumMerchant.continueTrade", after));
            }
            else
            {
                client.acceptDealDialogue = new Dialogue()
                    .SetText(client.displayName, L.Ui("PremiumMerchant.soldOut"))
                    .SetEndAction(() => DialogUIManager.Instance?.CurrentClientLeave(1f));
            }
        }

        internal void OnPremiumMerchantAfterAcceptBarter(PlayerStore store)
        {
            if (premiumMerchantPendingTrade <= 0 || !IsActivePremiumMerchant(store, out var client)) return;
            int traded = premiumMerchantPendingTrade;
            premiumMerchantPendingTrade = 0;
            premiumMerchantRemainingStock = Math.Max(0, premiumMerchantRemainingStock - traded);
            ClearPremiumMerchantFrontTokens();

            if (premiumMerchantRemainingStock > 0)
            {
                client.ReopenBusiness();
                if (client.barterOffer != null)
                    client.barterOffer.barterTextBody = L.F("PremiumMerchant.barterBody", premiumMerchantRemainingStock);
                client.repeatDialogue = new Dialogue()
                    .SetText(client.displayName, L.F("PremiumMerchant.barterBody", premiumMerchantRemainingStock));
                SyncPremiumMerchantFrontPacks(1);
                try { NegociationUIManager.Instance?.UpdateUI(); } catch { }
            }
            log.Log($"[DeepSpaceTCG] 高级卡牌商人以物换物成交：{traded} 枚宝可币 → {traded} 包高级卡包，剩余库存={premiumMerchantRemainingStock}");
        }

        internal void TrySpawnPremiumMerchant(StoreClientManager mgr)
        {
            if (!enabled || mgr == null || !PlayerStore.HasInstance) return;
            EnsurePremiumMerchantService();
            var svc = StoreService.FindServiceByID(PremiumMerchantServiceId);
            if (svc == null || !svc.IsActive()) return;
            var queue = mgr.GetClientStack();
            if (queue != null && queue.Exists(c => c != null && c.identifier == PremiumMerchantClientId)) return;
            mgr.AddClient(CreatePremiumMerchant());
            svc.isUsing = false;
            if (svc.currentCooldown <= 0 && svc.totalCooldown > 0)
                svc.currentCooldown = svc.totalCooldown;
            log.Log("[DeepSpaceTCG] 夜间服务已召唤高级卡牌商人进店");
        }

        internal static bool TryTranslateServiceMechanic(string key, out string text)
        {
            if (key == ServiceNameKey)
            {
                text = L.Ui("PremiumMerchant.serviceName");
                return true;
            }
            if (key == ServiceDescKey || key == ServiceTooltipKey)
            {
                text = L.Ui("PremiumMerchant.serviceTooltip");
                return true;
            }
            text = null;
            return false;
        }
    }

    [HarmonyPatch(typeof(LocHelper), nameof(LocHelper.GetLocalizedMechanic))]
    internal static class PremiumServiceLocPatch
    {
        private static bool Prefix(string __0, ref string __result)
        {
            if (Entry.TryTranslateServiceMechanic(__0, out var text))
            {
                __result = text;
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(LocHelper), nameof(LocHelper.GetLocalizedUI))]
    internal static class PremiumServiceUiLocPatch
    {
        private static bool Prefix(string __0, ref string __result)
        {
            if (Entry.TryTranslateServiceMechanic(__0, out var text))
            {
                __result = text;
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(EndOfDayUIManager), "BuildServiceRow")]
    internal static class PremiumServiceRowPatch
    {
        private static void Prefix(StoreService __0)
        {
            if (__0 != null && __0.id == Entry.PremiumMerchantServiceId)
            {
                __0.displayName = L.Ui("PremiumMerchant.serviceName");
                __0.description = L.Ui("PremiumMerchant.serviceTooltip");
            }
        }
    }

    [HarmonyPatch(typeof(StoreService), nameof(StoreService.HealIntroducedAfterLoad))]
    internal static class PremiumServiceHealPatch
    {
        private static void Postfix()
        {
            Entry.Active?.EnsurePremiumMerchantService();
        }
    }

    [HarmonyPatch(typeof(StoreClientManager), nameof(StoreClientManager.HandleServiceClient))]
    internal static class PremiumMerchantSpawnPatch
    {
        private static void Postfix(StoreClientManager __instance)
        {
            Entry.Active?.TrySpawnPremiumMerchant(__instance);
        }
    }

    [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.PlacedItemForBarter))]
    internal static class PremiumMerchantPlacedItemPatch
    {
        private static void Postfix(PlayerStore __instance)
        {
            Entry.Active?.OnPremiumMerchantItemPlaced(__instance);
        }
    }

    [HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.AcceptBarter))]
    internal static class PremiumMerchantAcceptBarterPatch
    {
        private static void Prefix(PlayerStore __instance)
        {
            Entry.Active?.OnPremiumMerchantBeforeAcceptBarter(__instance);
        }

        private static void Postfix(PlayerStore __instance)
        {
            Entry.Active?.OnPremiumMerchantAfterAcceptBarter(__instance);
        }
    }
}
