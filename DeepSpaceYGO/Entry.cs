using System;
using System.Collections.Generic;
using HarmonyLib;

namespace DeepSpaceYGO
{
    public sealed partial class Entry : IMod
    {
        internal const string Category = "DEEP_SPACE_YGO_CARDS";
        internal const string RarePlusTag = "ygo_r_plus";
        private const string PriceTag = "deep_space_ygo.price";
        private const string DayTag = "deep_space_ygo.day";
        internal const string PackSkinTag = "deep_space_ygo.pack_skin";
        internal const string RankTag = "deep_space_ygo.rank";
        internal const string PrintTag = "deep_space_ygo.print";
        internal static Entry Active;
        private string id;
        private ModLog log;
        private CardPool pool;
        private ArchetypeCatalog archetypes = ArchetypeCatalog.Empty;
        private bool tempTestMode;
        private int MerchantPrice => Acceptance.Price(tempTestMode,market.PackPrice);
        private Market market = new Market();
        private League league = new League();
        private OcgBanBook bans = OcgBanBook.Empty;
        private DialogueBook dialogues = new DialogueBook();
        private const string PremiumTag = "deep_space_ygo.premium_bp";
        private readonly Random random = new Random();
        private readonly Dictionary<string, Card> catalog = new Dictionary<string, Card>();
        private bool enabled;

        public void Init(ModManifest manifest)
        {
            id = manifest.ID;
            log = new ModLog(manifest);
        }

        public void OnEnable()
        {
            if (enabled) return;
            // LoadModDll calls OnEnable before it publishes this mod's folder.
            enabled = true;
            ModHook.OnModAssetsLoaded += AssetsLoaded;
            ModHook.OnModItemDirectoryInit += Register;
        }

        private void AssetsLoaded(LoadedMod mod)
        {
            if (mod.Manifest.ID == id && EnsureReady())
            {
                RefreshCovers(mod);
                PreheatFoil();
            }
        }

        private bool EnsureReady()
        {
            if (!enabled) return false;
            if (pool != null) return true;
            try
            {
                // Release defaults to Data/slots.csv and the regular market price.
                tempTestMode = Acceptance.Enabled(ModHelper.ReadModFileText(id,"Data/dev_test.csv"));
                market = new Market(ModHelper.ReadModFileText(id, "Data/market.csv"));
                try { dialogues = DialogueBook.Load(ModHelper.ReadModFileText(id, "Data/dialogues_zh.json")); }
                catch (Exception) { dialogues = new DialogueBook(); }
                art.Bind(id);
                var configured = new CardPool(ModHelper.ReadModFileText(id, "Data/cards.csv"),
                                    ModHelper.ReadModFileText(id, Acceptance.Slots(tempTestMode)));
                PrintIssue.Load(ModHelper.ReadModFileText(id, "Data/print_variants.csv"));
                pool = configured;
                log.Log($"YGO print variants loaded: {PrintIssue.Rows.Count}, chance={PrintIssue.Chance:0.###}");
            }
            catch (Exception ex)
            {
                log.Error("YGO cards unavailable: " + ex.Message);
                return false;
            }
            int localized=pool.ReadNames(ModHelper.ReadModFileText(id,"card_download_map_zh.csv"));
            log.Log($"YGO 中文卡名 {localized}/{pool.Count}");
            try
            {
                archetypes = ArchetypeCatalog.Load(ModHelper.ReadModFileText(id, "Data/archetypes.json"), pool);
                archetypes.BindSeries(pool);
                log.Log($"YGO archetypes {archetypes.Count}: {archetypes.Summary}");
            }
            catch (Exception ex)
            {
                archetypes = ArchetypeCatalog.Empty;
                log.Error("YGO archetypes unavailable: " + ex.Message);
            }
            try
            {
                bans = OcgBanBook.Load(ModHelper.ReadModFileText(id, "Data/ocg_ban_changes.json"));
                log.Log($"YGO OCG ban periods {bans.Count}");
            }
            catch (Exception ex)
            {
                bans = OcgBanBook.Empty;
                log.Error("YGO OCG ban history unavailable: " + ex.Message);
            }
            league.BindBans(bans);
            // Broken custom presets must never prevent physical items and saved IDs from registering.
            try { pool.SetDecks(DeckList.Parse(ModHelper.ReadModFileText(id,"Data/decks.json"))); }
            catch(Exception ex)
            {
                log.Error("YGO decks.json invalid, using bundled lineup: "+ex.Message);
                pool.SetDecks(new DeckList { decks=ReserveDecks.Create() });
            }
            catalog.Clear();
            catalog.Add(Market.Pack, null);
            foreach (Card card in pool.Cards) catalog.Add(Market.Prefix + card.Id, card);
            if (TypeHelper.MAJOR_TYPES_LIST != null && !TypeHelper.MAJOR_TYPES_LIST.Contains(Category))
                TypeHelper.MAJOR_TYPES_LIST.Add(Category);
            Active = this;
            RegisterLuckyCardLoot();
            YgoFoilFx.BindTuningOwner(id);
            ModHook.OnGameLoadedInit += ResetSession;
            ModHook.OnGameLoadedLate += StartMarket;
            ModHook.OnGoingSleepEarly += FinishDay;
            ModHook.OnWakingUpLate += StartMarket;
            ModHook.OnGenerateCustomerVeryLate += Schedule;
            ModHook.OnCreateTooltipLate += AppendCardTooltip;
            ModHelper.AddDebugFunction(id, ModHelper.DEBUG_CATEGORY_COMMAND, "YGO Pack Preview",
                () => log.Log(string.Join(" | ", Array.ConvertAll(pool.Draw(random), c => c.ToString()))));
            ModHelper.AddDebugFunction(id, ModHelper.DEBUG_CATEGORY_SPAWN, "YGO Packs", () => DebugWindow(true));
            ModHelper.AddDebugFunction(id, ModHelper.DEBUG_CATEGORY_SPAWN, "YGO Cards", () => DebugWindow(false));
            ModHelper.AddDebugFunction(id, ModHelper.DEBUG_CATEGORY_COMMAND, "YGO Audit", Audit);
            ModHelper.AddDebugFunction(id, ModHelper.DEBUG_CATEGORY_COMMAND, "YGO Weekly", ShowLeague);
            ModHelper.AddDebugFunction(id, ModHelper.DEBUG_CATEGORY_COMMAND, "Reset Intro Album", ResetBinder);
            ModHelper.AddDebugFunction(id, ModHelper.DEBUG_CATEGORY_COMMAND, "YGO Open Packs", DebugOpenPack);
            ModHelper.AddDebugFunction(id, ModHelper.DEBUG_CATEGORY_COMMAND, "DEBUG YGO Album", OpenPreferredBook);
            ModHelper.AddDebugFunction(id, ModHelper.DEBUG_CATEGORY_COMMAND, "YGO Reload Art", () =>
            {
                ClearPresentation();
                art.Clear();
                RefreshCovers(ModLoader.Mods.Find(m=>m.Manifest.ID==id));
                if(EmporiumEntry.Instance!=null) RefreshOpenAlbum();
            });
            ModHelper.AddDebugFunction(id, ModHelper.DEBUG_CATEGORY_COMMAND, "YGO FX Preview", PreviewEffects);
            ModHelper.AddDebugFunction(id, ModHelper.DEBUG_CATEGORY_COMMAND, "YGO Next Monday", Advance);
            ModHelper.AddDebugFunction(id, ModHelper.DEBUG_CATEGORY_SPAWN, "YGO Kaiba", ForceKaiba);
            ModHelper.AddDebugFunction(id, ModHelper.DEBUG_CATEGORY_SPAWN, "YGO Foil Acceptance Set", GrantFoilAcceptanceSet);
            foreach (Role role in Enum.GetValues(typeof(Role)))
            {
                if (role == Role.Fighter || role == Role.Specialist || role == Role.Kaiba) continue;
                Role selected = role;
                ModHelper.AddDebugFunction(id, ModHelper.DEBUG_CATEGORY_SPAWN, "YGO " + Visit.Title(selected),
                    () => ForceVisit(selected));
            }
            log.Log($"YGO ready: {pool.Count} cards + 1 booster + 1 album + 1 lucky card | temp_test_mode={tempTestMode} | merchant={MerchantPrice} | decks={pool.Decks.Length}");
            return true;
        }

        public void OnDisable()
        {
            if (!enabled) return;
            enabled = false;
            ModHook.OnModAssetsLoaded -= AssetsLoaded;
            ModHook.OnModItemDirectoryInit -= Register;
            if (pool == null) return;
            ClearPresentation();
            ResetTournamentUI();
            try { NetworkUpgrade.RemoveModUpgrades(id); } catch (Exception) { }
            favorRegistered = false;
            luckyLootRegistered = false;
            art.Clear();
            ClearKaibaSprite();
            ClearYumaSprite();
            ClearYugiSprite();
            pool = null;
            archetypes = ArchetypeCatalog.Empty;
            catalog.Clear();
            if (TypeHelper.MAJOR_TYPES_LIST != null)
                TypeHelper.MAJOR_TYPES_LIST.Remove(Category);
            Active = null;
            ModHook.OnGameLoadedInit -= ResetSession;
            ModHook.OnGameLoadedLate -= StartMarket;
            ModHook.OnGoingSleepEarly -= FinishDay;
            ModHook.OnWakingUpLate -= StartMarket;
            ModHelper.RemoveDebugFunctions(id);
            ModHook.OnGenerateCustomerVeryLate -= Schedule;
            ModHook.OnCreateTooltipLate -= AppendCardTooltip;
            profiles.Clear();
        }

        private void Register(ModItemDirectory directory)
        {
            // Directory creation may precede completion of asynchronous asset loading.
            if (!EnsureReady()) return;
            directory.Add(PrizeId,()=>ConfigurePrize(ItemDirectory.CreateEmptyItem(PrizeId)
                .SetSpriteAndShapeFromMod(id,"ygo_notice")));
            directory.Add(BinderId, () => ConfigureBinder(ItemDirectory.CreateEmptyItem(BinderId)
                .SetSpriteAndShapeFromMod(id, "album")));
            directory.Add(Market.LuckyCard, () => ConfigureLuckyCard(ItemDirectory.CreateEmptyItem(Market.LuckyCard)
                .SetSpriteAndShapeFromMod(id, "lucky_card")));
            foreach (var pair in catalog) directory.Add(pair.Key, () => Make(pair.Key, pair.Value));
        }

        private GameItem Make(string key, Card card)
        {
            var item = ItemDirectory.CreateEmptyItem(key);
            if (card == null)
                item.SetSpriteAndShapeFromMod(id, "booster");
            else
                item.SetSpriteAndShapeFromMod(id, EnsureCardItemSprite(card));
            return Configure(item, card);
        }

        internal void SetPackSkin(GameItem pack, string skin)
        {
            if (pack == null || string.IsNullOrEmpty(skin)) return;
            pack.ModifyTag(PackSkinTag, s => s.Enable().SetString(skin), false);
            pack.SetSprite(id, skin);
        }

        internal string GetPackSkin(GameItem pack)
        {
            if (pack == null) return "pack_01";
            string s = pack.ReadTagString(PackSkinTag);
            return string.IsNullOrEmpty(s) ? "pack_01" : s;
        }

        internal Card ResolveCard(GameItem item)
        {
            if (item?.identifier == null || !catalog.TryGetValue(item.identifier, out var baseCard) || baseCard == null)
                return null;
            if (item.IsTag(RankTag))
            {
                int rank = item.GetTagReadonly(RankTag).GetInt();
                if (baseCard.AllowsRank(rank))
                {
                    var printed = baseCard.AsPrinted(rank);
                    if (item.IsTag(PrintTag))
                    {
                        int code = item.GetTagReadonly(PrintTag).GetInt();
                        if (code >= 0 && code <= 3) printed = printed.WithPrint((PrintKind)code);
                    }
                    return printed;
                }
            }
            return baseCard;
        }

        private bool foilPreheatLogged;

        private void PreheatFoil()
        {
            bool ready = YgoFoilFx.TryGetFoilShader(out _, out _);
            if (foilPreheatLogged) return;
            foilPreheatLogged = true;
            log.Log(ready ? "YGO foil shader preheated" : "YGO foil shader preheat missed");
        }

        internal GameItem Configure(GameItem item, Card card)
        {
            item.SetStack(1);
            item.mayStackItemFunc = (a, b) => false;
            item.RemoveAllGameItemType();
            item.SetType(Category);
            item.SetGameItemType(Category);
            if(card!=null && CardPool.Rank(card)>=4) item.SetGameItemType(TypeHelper.LUXURY_ITEM);
            CardPackShape(item);
            if (card == null)
            {
                item.mayActivateSlotItemFunc = (p, inv, slot) => CanOpen(p);
                item.canActivateSlotItemFunc = item.mayActivateSlotItemFunc;
                item.onActivateSlotItemFunc = (p, inv, slot) => Tear(p);
            }
            else
            {
                int rank = CardPool.Rank(card);
                if (rank >= 0) item.ModifyTag(RankTag, state => state.Enable().SetInt(rank), false);
                item.ModifyTag(PrintTag, state => state.Enable().SetInt((int)card.Print), false);
                try { item.SetSprite(id, EnsureCardItemSprite(card)); }
                catch (Exception) { }
                string cat = string.IsNullOrEmpty(card.Category) ? "效果" : card.Category;
                CommonTooltipHelper.AddUniqueTypeTooltip(item, $"{card.DisplayRarity} · {cat}");
                item.mayActivateSlotItemFunc = (c, inv, slot) => enabled && !OpeningPointerLocked;
                item.canActivateSlotItemFunc = item.mayActivateSlotItemFunc;
                item.onActivateSlotItemFunc = (c, inv, slot) => ShowCardZoom(ResolveCard(c) ?? card);
            }
            item.onLoaded = restored =>
            {
                var resolved = card == null ? null : (ResolveCard(restored) ?? card);
                CardPackShape(restored);
                if (resolved != null)
                {
                    restored.SetSprite(id, EnsureCardItemSprite(resolved));
                    string cat = string.IsNullOrEmpty(resolved.Category) ? "效果" : resolved.Category;
                    CommonTooltipHelper.AddUniqueTypeTooltip(restored, $"{resolved.DisplayRarity} · {cat}");
                    restored.onActivateSlotItemFunc = (c, inv, slot) => ShowCardZoom(ResolveCard(c) ?? resolved);
                }
                else
                {
                    string skin = restored.ReadTagString(PackSkinTag);
                    restored.SetSprite(id, string.IsNullOrEmpty(skin) ? "pack_01" : skin);
                }
                restored.RemoveAllGameItemType();
                restored.SetGameItemType(Category);
                if(resolved!=null && CardPool.Rank(resolved)>=4) restored.SetGameItemType(TypeHelper.LUXURY_ITEM);
                Refresh(restored, resolved);
            };
            Refresh(item, card);
            return item;
        }

        private void Refresh(GameItem item, Card card)
        {
            item.name = card == null ? "YGO 卡包（未拆封）" : card.Name;
            int day = StoreStation.GetDayCounter();
            if (league != null && day >= 1)
            {
                int effectiveDay = day + league.offset;
                int weekNum = 1 + (effectiveDay - 1) / 7;
                if (effectiveDay >= 1 && (league.current == null || league.current.number != weekNum))
                    league.Sync(effectiveDay, false, pool, archetypes);
            }
            var status = card == null ? Status.Normal : league.StatusOf(card,pool);
            int premium = market.Premium(status);
            int price = market.Price(card, premium);
            item.ModifyTag(DayTag, state => state.Enable().SetInt(day), false);
            item.ModifyTag(PremiumTag, state => state.Enable().SetInt(premium), false);
            item.ModifyTag(PriceTag, state => state.Enable().SetInt(price), false);
            if (card != null && CardPool.Rank(card) >= 1) item.EnableTag(RarePlusTag);
            else if (item.IsTag(RarePlusTag)) item.DisableTag(RarePlusTag);
            item.SetValue(price);
            if (card == null)
            {
                item.shortDescription = "传说只要开到了红碎就可以卖掉卡离开下城区，但是白色的爆率不由得让人怀疑，里面真的塞了金卡吗？";
                item.flavorText = "";
            }
            else
            {
                string trend = CardTooltip.TrendTag(status);
                string cat = string.IsNullOrEmpty(card.Category) ? "效果" : card.Category;
                string tagText = $"{card.DisplayRarity} · {cat}";
                CommonTooltipHelper.AddUniqueTypeTooltip(item, trend != null ? $"{tagText} · {trend}" : tagText);
                item.shortDescription = "";
                item.flavorText = card.Description ?? "";
            }
        }

        private void AppendCardTooltip(RichTextBuilder builder, GameItem item)
        {
            if (builder == null || item?.identifier == null) return;
            if (item.identifier == Market.LuckyCard)
            {
                int opened = ModHelper.GetModDataInt(id, LuckyCountKey, 0);
                builder.AddLine($"已拆包：{opened}包", true, RenderHandler.ColorPalette.VeryLightGray);
                return;
            }
            if(item==wallCase && league?.current!=null)
            {
                var line=DeckStatus(tournamentDeck,pool,league,IsWeekendShopClosed());
                builder.AddLine(line.text,true,line.color);
                return;
            }
            var card = ResolveCard(item);
            if (card != null)
                CardTooltip.AppendEntityLines(builder, card, league.StatusOf(card,pool));
        }
        private void Audit()
        {
            var client = PlayerStore.Instance.currentClientInstance?.GetClientBlueprint();
            if (client != null && profiles.TryGetValue(client, out var visit))
                log.Log($"YGO {visit.Name} budget={client.GetBudget()} favorite={visit.favorite}");
            int count = 0;
            foreach (var item in EmporiumEntry.Instance.GetAllItems())
            {
                if (item?.identifier == null || !catalog.ContainsKey(item.identifier)) continue;
                count++;
                log.Log($"{item.identifier} owned={GeneralHelper.IsItemOwned(item)} card={item.IsGameItemType(Category)} " +
                    $"day={item.GetTagReadonly(DayTag).GetInt()} bp={item.GetTagReadonly(PremiumTag).GetInt()} price={item.GetTagReadonly(PriceTag).GetInt()} unit={item.unitValue} offer={item.GetNegociatedValue()}");
            }
            log.Log($"YGO audit: {count} items");
        }

        private void RefreshMarket()
        {
            var emp = EmporiumEntry.Instance;
            if (emp == null) return;
            var all = new List<GameItem>(emp.GetAllItems());
            if(deckGrid!=null) all.AddRange(deckGrid.childItems);
            if (emp.backInvinvElementCounter != null)
                GraphUtils.CollectAllChildrenType(emp.backInvinvElementCounter, all);
            if (emp.bazarLeftinvElement != null)
                GraphUtils.CollectAllChildrenType(emp.bazarLeftinvElement, all);
            if (emp.swapBufferElement != null)
                GraphUtils.CollectAllChildrenType(emp.swapBufferElement, all);

            var visited = new HashSet<GameItem>();
            int cardCount = 0;
            int trendCount = 0;
            foreach (var item in all)
            {
                if (item == null || !visited.Add(item) || item.identifier == null) continue;
                if (catalog.ContainsKey(item.identifier))
                {
                    var card = ResolveCard(item);
                    Refresh(item, card);
                    if (card != null)
                    {
                        cardCount++;
                        if (league.StatusOf(card,pool) != Status.Normal) trendCount++;
                    }
                }
            }
            RefreshOpenAlbum();
            log.Log($"YGO 行情刷新完成：实体卡 {cardCount} 张（含赛事标签 {trendCount} 张），游戏王卡册估值 {AllBooksValue()}");
        }

        private void GrantFoilAcceptanceSet()
        {
            if (!enabled || pool == null || EmporiumEntry.Instance == null || !PlayerStore.HasInstance) return;
            var samples = new (string id, int rank, PrintKind print)[]
            {
                ("ygo_001", 2, PrintKind.Standard),
                ("ygo_001", 3, PrintKind.Standard),
                ("ygo_001", 4, PrintKind.Standard),
                ("ygo_001", 5, PrintKind.Standard),
                ("ygo_001", 6, PrintKind.Standard),
                ("ygo_001", 7, PrintKind.Standard),
                ("ygo_001", 5, PrintKind.Holographic),
                ("ygo_001", 6, PrintKind.Rainbow),
                ("ygo_001", 7, PrintKind.Starlight)
            };
            int done = 0;
            foreach (var sample in samples)
            {
                var baseCard = pool.Find(sample.id);
                if (baseCard == null || !baseCard.AllowsRank(sample.rank)) continue;
                var card = baseCard.AsPrinted(sample.rank).WithPrint(sample.print);
                var staged = new List<GameItem>(1);
                if (!PlaceOwned(Market.Prefix + card.Id, false, staged, card))
                {
                    foreach (var item in staged) item?.Destroy();
                    break;
                }
                done++;
            }
            Report($"验收卡已放入背包 {done}/{samples.Length}。该入口不改变正式卡包概率。");
        }
    }

    [HarmonyPatch(typeof(TypeHelper), nameof(TypeHelper.GetTypeDisplayName))]
    internal static class CardTypeName
    {
        private static bool Prefix(string __0, ref string __result)
        {
            if (__0 != Entry.Category) return true;
            __result = "卡牌";
            return false;
        }
    }
}

