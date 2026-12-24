using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace DeepSpaceYGO
{
    public sealed partial class Entry
    {
        private readonly Dictionary<StoreClient, Visit> profiles = new Dictionary<StoreClient, Visit>();

        internal static bool CardVisit(StoreClient c) =>
            c?.identifier?.StartsWith("deep_space_ygo.visit.",StringComparison.Ordinal)==true ||
            c?.identifier?.StartsWith("deep_space_ygo.showcase.",StringComparison.Ordinal)==true ||
            c?.identifier==KaibaId;

        // Keep all vanilla story nodes in their original relative order.
        internal static void ProtectRent(List<StoreClient> queue,bool rentClosed)
        {
            if(rentClosed) { queue.RemoveAll(c=>CardVisit(c) || c?.identifier==MentorId || c?.identifier==KaibaId); return; }
            int rent=queue.FindIndex(c=>c?.identifier=="landlord");
            if(rent<0) return;
            for(int i=rent+1;i<queue.Count;i++)
            {
                var visitor=queue[i];
                if(!CardVisit(visitor) && visitor?.identifier!=MentorId && visitor?.identifier!=KaibaId) continue;
                queue.RemoveAt(i);
                queue.Insert(rent++,visitor);
            }
        }

        private static bool RentClosed(List<StoreClient> queue)
        {
            var store=PlayerStore.Instance;
            if(store.currentClientInstance?.GetClientBlueprint()?.identifier=="landlord") return true;
            return store.GetRentDayCounter()==0 && !store.IsPropertyPaid && !store.isPayingMortgage &&
                   !queue.Exists(c=>c?.identifier=="landlord");
        }

        internal static bool HasCardGuest(List<StoreClient> queue) =>
            queue.Exists(c=>CardVisit(c) && c.identifier!="deep_space_ygo.visit.Merchant");

        private void Schedule(StoreClientManager manager)
        {
            if (league.agenda?.day != Today) StartMarket();
            var plan=league.agenda;
            if(plan==null) return;
            var queue=manager.GetClientStack();
            bool closed=RentClosed(queue);
            ProtectRent(queue,closed);
            RestoreProfiles(queue);
            if(!plan.queued)
            {
                // Repeated showcase predictions can create several buyers before VeryLate.
                bool claimed=false;
                queue.RemoveAll(c=>{
                    if(!CardVisit(c) || c.identifier=="deep_space_ygo.visit.Merchant") return false;
                    if(!claimed) { claimed=true; return false; }
                    profiles.Remove(c);
                    return true;
                });
                var admitted=new List<Visit>();
                // A vanilla showcase prediction consumes the same guest slot.
                bool guest=HasCardGuest(queue);
                foreach(var client in queue)
                    if(CardVisit(client) && profiles.TryGetValue(client,out var existing)) admitted.Add(existing);
                foreach(var scheduled in plan.visits)
                {
                    if(closed) break;
                    var visit=scheduled;
                    if(visit.role==Role.Merchant)
                    {
                        if(queue.Exists(c=>c?.identifier=="deep_space_ygo.visit.Merchant")) continue;
                    }
                    else
                    {
                        if(guest) continue;
                        if(!visit.Seller && visit.role!=Role.Kaiba && plan.upperRoll && queue.Exists(IsUpperVisitor))
                            visit=Visit.Create(Role.Collector,pool,random,archetypes);
                    }
                    if(!Queue(manager,visit,false)) continue;
                    admitted.Add(visit);
                    if(visit.role!=Role.Merchant) guest=true;
                }
                plan.visits=admitted.ToArray();
                plan.queued=true;
                SaveLeague();
            }
            ArrangeIntro(manager);
        }

        internal const string UpperFaction = "FACTION_UPPER_LEVEL";

        internal static bool IsUpperVisitor(StoreClient c) => c!=null && c.clientFaction==UpperFaction &&
            (c.identifier=="upperLowerVisitor" || c.identifier=="upperLowerVisitorLuxury");

        internal static bool IsUpperAreaNpc(StoreClient c) =>
            c!=null && c.clientFaction==UpperFaction &&
            (IsUpperVisitor(c) || c.identifier==KaibaId ||
             c.identifier=="deep_space_ygo.visit.Collector" ||
             c.identifier=="deep_space_ygo.showcase.Collector" ||
             c.identifier==ShowcaseCollectorId);

        internal static bool HasKaiba(List<StoreClient> queue) =>
            queue!=null && queue.Exists(c=>c?.identifier==KaibaId);

        internal static StoreClient CreateUpperKaibaTemplate() => StoreClientList.CreateUpperLowerVisitorLuxury();

        private void RestoreProfiles(List<StoreClient> queue)
        {
            if (queue == null) return;
            foreach (var client in queue)
            {
                if (client == null || !CardVisit(client)) continue;
                if (profiles.TryGetValue(client, out var existing))
                {
                    ApplyYumaIdentity(client, existing, true);
                    ApplyYugiIdentity(client, existing, true);
                    continue;
                }
                if (league?.agenda?.visits == null)
                {
                    ApplyYumaIdentity(client, null, false);
                    ApplyYugiIdentity(client, null, false);
                    continue;
                }
                Visit match = null;
                if (client.identifier == KaibaId)
                    match = league.agenda.visits.FirstOrDefault(v => v?.role == Role.Kaiba);
                else if (client.identifier.StartsWith(id + ".visit.", StringComparison.Ordinal) ||
                         client.identifier.StartsWith(id + ".showcase.", StringComparison.Ordinal))
                {
                    string roleName = client.identifier.Substring(client.identifier.LastIndexOf('.') + 1);
                    if (Enum.TryParse(roleName, out Role role))
                    {
                        if (role == Role.Fighter || role == Role.Specialist) role = Role.Fan;
                        match = league.agenda.visits.FirstOrDefault(v => v?.role == role);
                    }
                }
                if (match != null)
                {
                    profiles[client] = match;
                    ApplyYumaIdentity(client, match, true);
                    ApplyYugiIdentity(client, match, true);
                }
                else
                {
                    ApplyYumaIdentity(client, null, false);
                    ApplyYugiIdentity(client, null, false);
                }
            }
        }

        internal string SeriesLabel(string seriesId)
        {
            string label = archetypes?.SeriesLabel(seriesId);
            return string.IsNullOrEmpty(label) ? (seriesId ?? "") : label;
        }

        private void ForceVisit(Role role)
        {
            var visit = Visit.Create(role, pool, random, archetypes);
            bool added = Queue(PlayerStore.Instance.storeClientManager, visit, true);
            Report(added ? visit.Name + "已排在下一位，当前交易不会中断。" : "原版队列未接收该访客。");
        }

        // Separate factory so a future merchant portrait/template can be supplied here.
        private static StoreClient MerchantTemplate() => StoreClientListSupplier.CreateScavHouseholdSeller();

        private bool Queue(StoreClientManager manager, Visit visit, bool next)
        {
            var queue=manager.GetClientStack();
            if(RentClosed(queue)) return false;
            if(visit.role==Role.Kaiba && HasKaiba(queue)) return false;
            var client = visit.role switch
            {
                Role.Merchant => MerchantTemplate(),
                Role.Duelist => StoreClientListSupplier.CreateScavMaterialSeller(),
                Role.Collector => StoreClientList.CreateUpperLowerVisitorLuxury(),
                Role.Bankrupt => StoreClientList.CreateScavGeneral(),
                Role.Kaiba => MakeKaiba(visit),
                _ => StoreClientList.CreateSpacerClientFood()
            };
            client.identifier = visit.role == Role.Kaiba ? KaibaId : id + ".visit." + visit.role;
            client.AddTag(client.identifier);
            client.displayName = visit.DisplayName(client.displayName);
            if (visit.role == Role.Kaiba || visit.role == Role.Collector)
                client.clientFaction = UpperFaction;
            ModHelper.SetClientSource(client, id);
            if (visit.role == Role.Bankrupt)
            {
                var offer = CreateBankruptBarter();
                client.SetBarterOffer(offer);
                client.mainDialogue = new Dialogue().SetText(client.displayName, dialogues.bankrupt_greeting)
                    .SetEndAction(() =>
                    {
                        if (!enabled || PlayerStore.Instance.currentClientInstance?.GetClientBlueprint() != client)
                            return;
                        client.barterOffer?.InstanciateOffer();
                    });
            }
            else if (visit.Seller)
            {
                client.isOfferWholesale = false;
                string line = visit.role == Role.Merchant
                    ? dialogues.FormatMerchant(MerchantPrice)
                    : dialogues.duelist_greeting;
                bool offered = false;
                string visitSkin = visit.role == Role.Merchant
                    ? StarArt.PackSkins[random.Next(StarArt.PackSkins.Length)]
                    : null;

                bool TryStockMerchantPack()
                {
                    if (!enabled || !PlayerStore.HasInstance) return false;
                    var booster = ModHelper.SpawnItem(Market.Pack);
                    if (booster == null) return false;
                    SetPackSkin(booster, visitSkin);
                    if (tempTestMode)
                    {
                        booster.SetValue(MerchantPrice);
                        booster.shortDescription = "验收特价 1 Credit · 购入后恢复正式市价";
                    }
                    if (!PlayerStore.Instance.TryAddDirectSellingItemToTable(booster))
                    {
                        booster.Destroy();
                        return false;
                    }
                    return true;
                }

                if (visit.role == Role.Merchant)
                {
                    // Modeled after native Lottery Merchant (StoreClient.onItemSold): refill table automatically after every pack purchase.
                    client.onItemSold += (soldItem, paidPrice) =>
                    {
                        if (!enabled || soldItem == null || soldItem.identifier != Market.Pack) return;
                        if (!PlayerStore.HasInstance || PlayerStore.Instance.currentClientInstance?.GetClientBlueprint() != client) return;
                        try
                        {
                            int refilled = 0;
                            for (int i = 0; i < 4 && TryStockMerchantPack(); i++) refilled++;
                            if (refilled > 0)
                                log.Log($"卡牌商人自动补货 +{refilled} 包 2×3 卡包（皮肤 {visitSkin}）");
                        }
                        catch (Exception ex) { log.Error("卡牌商人自动补货异常: " + ex); }
                    };
                }

                client.mainDialogue = new Dialogue().SetText(client.displayName, line).SetEndAction(() =>
                {
                    if (!enabled || offered || PlayerStore.Instance.currentClientInstance?.GetClientBlueprint() != client) return;
                    offered = true;
                    try
                    {
                        int placed = 0;
                        if (visit.role == Role.Merchant)
                        {
                            // Fill trade table completely with 2x3 packs (unlimited restock while in store)
                            for (int i = 0; i < 20 && TryStockMerchantPack(); i++) placed++;
                            log.Log($"卡牌商人进店铺满 {placed} 包 2×3 卡包（皮肤 {visitSkin}，支持买后自动无限补货）");
                        }
                        else
                        {
                            foreach (string key in visit.stock)
                            {
                                if (!PlayerStore.Instance.TryAddDirectSellingItemToTable(key)) break;
                                placed++;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        log.Error("YGO 访客上架商品异常: " + ex);
                    }
                });
            }
            else if (visit.role == Role.Kaiba)
            {
                ConfigureKaiba(client, visit);
            }
            else
            {
                ConfigureBuyer(client, visit);
                client.mainDialogue = new Dialogue().SetText(client.displayName,
                    dialogues.FormatBuyer(visit.budget, visit.role, SeriesLabel(visit.favorite))).SetEndAction(() => { });
            }
            profiles[client] = visit;
            ApplyYumaIdentity(client, visit, false);
            ApplyYugiIdentity(client, visit, false);
            if (next) manager.AddNextClient(client);
            else manager.AddClient(client);
            if(queue.Contains(client))
            {
                ProtectRent(queue,false);
                return true;
            }
            profiles.Remove(client);
            log.Warning("Visit not queued: " + visit.Name);
            return false;
        }

        private const string ShowcaseBuyerId = "deep_space_ygo.showcase_buyer";
        private const string ShowcaseCollectorId = "deep_space_ygo.showcase_collector";

        internal StoreClient CreateShowcaseBuyer(bool collector)
        {
            Role role = collector ? Role.Collector : Role.Fan;
            var visit = Visit.Create(role, pool, random, archetypes);
            var client = collector
                ? StoreClientList.CreateUpperLowerVisitorLuxury()
                : StoreClientList.CreateSpacerClientFood();
            client.identifier = id + ".showcase." + role;
            client.AddTag(client.identifier);
            client.displayName = visit.DisplayName(client.displayName);
            ModHelper.SetClientSource(client, id);
            ConfigureBuyer(client, visit);
            client.mainDialogue = new Dialogue().SetText(client.displayName,
                dialogues.FormatBuyer(visit.budget, visit.role, SeriesLabel(visit.favorite))).SetEndAction(() => { });
            profiles[client] = visit;
            return client;
        }

        [HarmonyPatch(typeof(ShowcaseHelper), nameof(ShowcaseHelper.CreateClientByStockType))]
        internal static class ShowcaseCardTypeClient
        {
            private static bool Prefix(string type, ref string __result)
            {
                if (type != Category || Active == null || !Active.enabled) return true;
                bool hasHighRarity = false;
                var showcase = EmporiumEntry.Instance?.showcaseElement;
                if (showcase != null)
                {
                    foreach (var it in showcase.childItems)
                    {
                        var c = Active.ResolveCard(it);
                        if (c != null && CardPool.Rank(c) >= 2)
                        {
                            hasHighRarity = true;
                            break;
                        }
                    }
                }
                int totalVal = ShowcaseHelper.GetTypeTotalValue(Category);
                __result = (hasHighRarity || totalVal >= 1500) ? ShowcaseCollectorId : ShowcaseBuyerId;
                return false;
            }
        }

        [HarmonyPatch(typeof(StoreClientListDict), nameof(StoreClientListDict.CreateStoreClient))]
        internal static class ShowcaseCardClientFactory
        {
            private static bool Prefix(string identifier, ref StoreClient __result)
            {
                if (Active == null || !Active.enabled) return true;
                if (identifier == MentorId)
                {
                    __result = Active.MakeMentor();
                    return false;
                }
                if (identifier == KaibaId)
                {
                    __result = Active.MakeKaibaFromSave();
                    return false;
                }
                if (identifier == ShowcaseBuyerId ||
                    identifier == "deep_space_ygo.showcase.Fighter" ||
                    identifier == "deep_space_ygo.showcase.Specialist" ||
                    identifier == "deep_space_ygo.visit.Fighter" ||
                    identifier == "deep_space_ygo.visit.Specialist")
                {
                    __result = Active.CreateShowcaseBuyer(false);
                    if (identifier.StartsWith("deep_space_ygo.visit.", StringComparison.Ordinal))
                        __result.identifier = identifier;
                    return false;
                }
                if (identifier == ShowcaseCollectorId)
                {
                    __result = Active.CreateShowcaseBuyer(true);
                    return false;
                }
                return true;
            }
        }

        internal static void ConfigureBuyer(StoreClient client, Visit visit)
        {
            client.clientBuyingTagList.Clear();
            client.clientBuyingTagList.Add(Category);
            if(visit.role==Role.Collector) client.useClientBudget=true;
            client.clientBuyingIdList.Clear();
            client.SetClientBudget(visit.budget);
            client.isRequireVariety = false;
        }

        // Native food multi-offer pattern: three AddOfferSet actions + one requiredItemTag condition.
        internal static BarterOffer CreateBankruptBarter()
        {
            var offer = new BarterOffer
            {
                barterTextBody = "用一张银字及以上卡牌换物资",
                acceptedResponse = "成了，这堆给你。",
                deniedResponse = "这不是我想要的卡。"
            };
            offer.AddOfferSet(() =>
            {
                for (int i = 0; i < 8; i++)
                    PlayerStore.Instance.AddDirectSellingItemToTable("dream_dust");
            });
            offer.AddOfferSet(() =>
            {
                for (int i = 0; i < 5; i++)
                    PlayerStore.Instance.AddDirectSellingItemToTable("water_ration");
            });
            offer.AddOfferSet(() =>
            {
                for (int i = 0; i < 2; i++)
                    PlayerStore.Instance.AddDirectSellingItemToTable("small_raw_meat");
            });
            offer.conditions.Add(new BarterCondition
            {
                requiredItemTag = RarePlusTag,
                requiredDisplay = "银字及以上卡牌"
            });
            return offer;
        }

        internal bool BankruptAccepts(GameItem item)
        {
            if (item == null) return false;
            if (IsBannedCard(item)) return false;
            return true;
        }

        // Null delegates to vanilla. Matching both predicates also covers specialist dialogue.
        internal static bool? Decision(StoreClient client, GameItem item)
        {
            if (item?.identifier == null || !client.IsClientBuying()) return null;
            var mod = Active;
            if(mod!=null && client?.identifier==KaibaId)
                return mod.KaibaAccepts(item);
            if(mod!=null && mod.profiles.TryGetValue(client,out var buyer) &&
               buyer.role==Role.Collector &&
               mod.ResolveCard(item)==null) return false;
            bool yugi = client?.identifier=="deep_space_ygo.visit.Yugi" ||
                        (mod!=null && mod.profiles.TryGetValue(client, out var yugiVisit) && yugiVisit.role==Role.Yugi);
            if (yugi && (item.identifier == Market.Pack || mod?.ResolveCard(item)==null)) return false;
            if (item.identifier == Market.Pack) return true;
            var card = mod?.ResolveCard(item);
            if (card == null) return null;
            var status = mod.league.StatusOf(card,mod.pool);
            if (!mod.profiles.TryGetValue(client, out var visit))
                return status == Status.Banned ? false : (bool?)null;
            if (status == Status.Banned && !Visit.AllowsBannedCards(visit.role)) return false;
            int percent = visit.OfferPercent(card, status, mod.archetypes);
            // Affordability and over-budget donation are handled by vanilla negotiation.
            return percent > 0;
        }

        internal int Offer(GameItem item, out Visit visit,out Status? collectorStatus)
        {
            collectorStatus=null;
            visit=null;
            var card = ResolveCard(item);
            if (card == null ||
                !PlayerStore.HasInstance || !GeneralHelper.IsItemOwned(item) || item.parentInventory == null ||
                EmporiumEntry.Instance == null || item.parentInventory != EmporiumEntry.Instance.backInvinvElement) return 100;
            var client = PlayerStore.Instance.currentClientInstance?.GetClientBlueprint();
            if (client == null || !profiles.TryGetValue(client, out visit) || visit.Seller || visit.role==Role.Kaiba) return 100;
            var status=league.StatusOf(card,pool);
            if(visit.role==Role.Collector) collectorStatus=status;
            return visit.OfferPercent(card,status,archetypes);
        }
    }

    // BuildInfoBlock filters interests through ALL_TYPES_LIST. Keep custom entries
    // out of global random-type pools outside the native layout call.
    [HarmonyPatch(typeof(NegociationUIManager),"BuildInfoBlock")]
    internal static class CardInterests
    {
        internal static List<string> IncludeCardType(StoreClient client,List<string> types)
        {
            if(client?.clientBuyingTagList?.Contains(Entry.Category)!=true || types.Contains(Entry.Category)) return null;
            types.Add(Entry.Category);
            return types;
        }
        private static void Prefix(StoreClient __0,out List<string> __state) =>
            __state=IncludeCardType(__0,TypeHelper.ALL_TYPES_LIST);

        internal static void Finalizer(List<string> __state) => __state?.Remove(Entry.Category);
    }

    internal static class FanBonusFeature
    {

        // Same stage and public modifier as RetailMarkupBuy. Only the native
        // quote and its breakdown see this feature, never the card's saved tags.
        internal static ItemFeature Attach(GameItem item, Role role)
        {
            string Id = "deep_space_ygo.fan_bonus";
            string title = "情怀加成";
            int modVal = Visit.FanBonus;
            if(item.itemFeatures.Exists(f=>f.identifier==Id)) return null;
            var bonus=new ItemFeature(ItemFeature.FeatureType.ClientTemporary)
                {identifier=Id,category=Id,valueStage=ItemFeature.ValueStage.Market,isFeatureMatch=true}
                .SetPublicDisplay(title).SetActualDisplay(title)
                .SetPreExposedValueMod(modVal,true);
            item.AddItemFeature(bonus);
            return bonus;
        }

        internal static void Remove(GameItem item,ItemFeature bonus)
        {
            if(bonus!=null) item.RemoveItemFeature(bonus);
        }

        internal static ItemFeature Begin(GameItem item,out int otherPercent,out Status? collectorStatus)
        {
            collectorStatus=null;
            otherPercent=100;
            var entry=Entry.Active;
            if(entry==null) return null;
            int percent=entry.Offer(item,out var visit,out collectorStatus);
            if(visit?.role==Role.Kaiba) return null;
            if(percent<=100) return null;
            if(visit.role==Role.Fan) return Attach(item,visit.role);
            otherPercent=percent;
            return null;
        }
    }

    [HarmonyPatch(typeof(GameItem), nameof(GameItem.GetNegociatedValue))]
    internal static class BuyerPremium
    {
        private static void Prefix(GameItem __instance,out (ItemFeature bonus,int percent) __state)
        {
            var bonus=FanBonusFeature.Begin(__instance,out var percent,out _);
            __state=(bonus,percent);
        }
        private static void Postfix((ItemFeature bonus,int percent) __state, ref long __result)
        {
            if(__state.percent>100) __result=Visit.Quote(__result,__state.percent);
        }
        private static void Finalizer(GameItem __instance,(ItemFeature bonus,int percent) __state) =>
            FanBonusFeature.Remove(__instance,__state.bonus);
    }

    // The original section builder copies feature references into the expanded
    // row and accounts for their height before rendering the section.
    [HarmonyPatch(typeof(NegociationUIManager),"AddFeatureSection")]
    internal static class FanSettlement
    {
        private static void Prefix(GameItem __0,ItemFeature.ValueStage __1,
            out (ItemFeature bonus,int premium,Status? collectorStatus,bool yugiBonus) __state)
        {
            __state=default;
            if(__1!=ItemFeature.ValueStage.Market) return;
            var bonus=FanBonusFeature.Begin(__0,out int percent,out Status? collectorStatus);
            var client=PlayerStore.HasInstance ? PlayerStore.Instance.currentClientInstance?.GetClientBlueprint() : null;
            bool yugi=client?.identifier=="deep_space_ygo.visit.Yugi" && percent>100;
            __state=(bonus,percent-100,collectorStatus,yugi);
        }

        // BuyerPremium already multiplies the final rounded quote. This feature lives
        // only in the native display list, never in GameItem.itemFeatures.
        internal static void AppendPremium(string heading,List<(string,List<ItemFeature>)> rows,int premium,Status? collectorStatus, bool yugiBonus=false)
        {
            if(premium<=0 || (!collectorStatus.HasValue && !yugiBonus)) return;
            string label=yugiBonus ? "黑魔导加成" : (collectorStatus==Status.Banned ? "禁卡溢价" : "收藏加成");
            string id=yugiBonus ? "deep_space_ygo.yugi_premium_display" : "deep_space_ygo.collector_premium_display";
            var features=rows.Find(r=>r.Item1==heading).Item2;
            if(features==null)
            {
                features=new List<ItemFeature>();
                rows.Add((heading,features));
            }
            if(features.Exists(f=>f.identifier==id)) return;
            features.Add(new ItemFeature(ItemFeature.FeatureType.ClientTemporary)
                {identifier=id,category=id,valueStage=ItemFeature.ValueStage.Market,isFeatureMatch=true}
                .SetPublicDisplay(label).SetActualDisplay(label)
                .SetPreExposedValueMod(premium,true));
        }

        private static void Postfix(string __2,List<(string,List<ItemFeature>)> __3,
            (ItemFeature bonus,int premium,Status? collectorStatus,bool yugiBonus) __state) =>
            AppendPremium(__2,__3,__state.premium,__state.collectorStatus,__state.yugiBonus);

        private static void Finalizer(GameItem __0,(ItemFeature bonus,int premium,Status? collectorStatus,bool yugiBonus) __state) =>
            FanBonusFeature.Remove(__0,__state.bonus);
    }

    [HarmonyPatch(typeof(StoreClient), nameof(StoreClient.IsClientBuyingThisItem),
        new Type[] { typeof(GameItem), typeof(bool) })]
    internal static class PackAcceptance
    {
        internal static bool Prefix(StoreClient __instance, GameItem __0, ref bool __result)
        {
            bool? result = Entry.Decision(__instance, __0);
            if (!result.HasValue) return true;
            __result = result.Value;
            return false;
        }
    }

    [HarmonyPatch(typeof(StoreClient), nameof(StoreClient.willAcceptItem), MethodType.Getter)]
    internal static class PackPreference
    {
        internal static void Postfix(StoreClient __instance, ref Func<GameItem, bool> __result)
        {
            if (__result == null || !__instance.IsClientBuying()) return;
            var original = __result;
            __result = item => Entry.Decision(__instance, item) ?? original(item);
        }
    }

    [HarmonyPatch(typeof(BarterCondition), nameof(BarterCondition.IsItemValid))]
    internal static class BankruptBanGate
    {
        private static void Postfix(GameItem __0, ref bool __result)
        {
            if (!__result) return;
            var entry = Entry.Active;
            if (entry == null || !PlayerStore.HasInstance) return;
            var client = PlayerStore.Instance.currentClientInstance?.GetClientBlueprint();
            if (client?.identifier != "deep_space_ygo.visit.Bankrupt") return;
            if (!entry.BankruptAccepts(__0)) __result = false;
        }
    }
}
