using System;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace DeepSpaceTCG
{
    public sealed partial class Entry : IMod
    {
        internal const string Category = "DEEP_SPACE_TCG_CARDS";
        internal const string RarePlusTag = "tcg_r_plus";
        private const string PriceTag = "deep_space_tcg.price";
        private const string DayTag = "deep_space_tcg.day";
        internal const string PackSkinTag = "deep_space_tcg.pack_skin";
        internal static Entry Active;
        private string id;
        private ModLog log;
        private CardPool pool;
        private CardPool sv2aPool;
        private static readonly string[] MixedPackSkins = { "pack_02", "pack_03", "pack_04" };
        private bool tempTestMode;
        private int MerchantPrice => Acceptance.Price(tempTestMode,market.PackPrice);
        private Market market = new Market();
        private League league = new League();
        private DialogueBook dialogues = new DialogueBook();
        private const string PremiumTag = "deep_space_tcg.premium_bp";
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
            if (mod.Manifest.ID == id && EnsureReady()) RefreshCovers(mod);
        }

        private void LoadLanguage(Locale locale)
        {
            LocalizationManager.Load(locale == null ? "en" : locale.Identifier.Code,
                path=>ModHelper.ReadModFileText(id,path), s=>log.Log(s), s=>log.Warning(s));
            foreach (var dlc in expansions.Values)
            {
                LocalizationManager.MergeExpansion(dlc, s => log.Warning(s));
                LocalizationManager.MergeExpansionNpcs(dlc, s => log.Warning(s));
            }
            if (pool == null || !PlayerStore.HasInstance || EmporiumEntry.Instance == null) return;
            // A locale change must not reroll market prices or alter canonical names.
            foreach (var item in MarketItems(EmporiumEntry.Instance))
                if (item?.identifier != null && catalog.TryGetValue(item.identifier, out var card) && card != null)
                    item.name = card.DisplayName;
                else if (item?.identifier != null && expansions.TryGetValue(item.identifier, out var dlc))
                    item.name = dlc.Title;
            RefreshOpenAlbum();
        }

        internal static CardPool LoadBasePool(Func<string,string> read, bool test, Action<string> warn, out string slots)
        {
            string cards = read("Data/cards.csv");
            string path = Acceptance.Slots(test);
            try
            {
                slots = read(path);
                return new CardPool(cards, slots);
            }
            catch (FormatException ex) when (ex.Message.StartsWith("slots.csv", StringComparison.Ordinal))
            {
                warn($"TCG {path}: {ex.Message}. Using Data/slots.release.csv");
                slots = read("Data/slots.release.csv");
                return new CardPool(cards, slots);
            }
        }

        private bool EnsureReady()
        {
            if (!enabled) return false;
            if (pool != null) return true;
            string slots;
            try
            {
                // Release defaults to Data/slots.csv and the regular market price.
                tempTestMode = Acceptance.Enabled(ModHelper.ReadModFileText(id,"Data/dev_test.csv"));
                market = new Market(ModHelper.ReadModFileText(id, "Data/market.csv"));
                LoadLanguage(ModHelper.GetCurrentLocale());
                art.Bind(id);
                pool = LoadBasePool(path => ModHelper.ReadModFileText(id, path), tempTestMode,
                    s => log.Warning(s), out slots);
            }
            catch (Exception ex)
            {
                log.Error("TCG cards unavailable: " + ex);
                return false;
            }
            LocalizationSettings.SelectedLocaleChanged += LoadLanguage;
            PtcgFoil.Load(id);
            LoadPremiumConfigs();
            int localized=pool.ReadNames(ModHelper.ReadModFileText(id,"card_download_map_zh.csv"));
            log.Log($"TCG 中文卡名 {localized}/{pool.Count}");
            try
            {
                int battleRows = BattleCatalog.Load(ModHelper.ReadModFileText(id, "Data/battle_cards.csv"));
                log.Log($"TCG battle_cards {battleRows}");
            }
            catch (Exception ex)
            {
                BattleCatalog.Clear();
                log.Warning("TCG battle_cards.csv unavailable, using fallback battle specs: " + ex.Message);
            }
            try
            {
                int effectRows = EffectCatalog.LoadBase(ModHelper.ReadModFileText(id, "Data/battle_effects.json"));
                log.Log($"TCG battle_effects {effectRows}");
            }
            catch (Exception ex)
            {
                EffectCatalog.Clear();
                EffectCatalog.EnsureDefaults();
                log.Warning("TCG battle_effects.json unavailable, using default DSL only: " + ex.Message);
            }
            sv2aPool = pool.CreateSubset(c => c.Series != null && c.Series.Contains("151"));
            if (sv2aPool != null) log.Log($"TCG 内置系列包 SV2a(151): {sv2aPool.Count} cards");
            // Broken custom presets must never prevent physical items and saved IDs from registering.
            try { pool.SetDecks(DeckList.Parse(ModHelper.ReadModFileText(id,"Data/decks.json"))); }
            catch(Exception ex)
            {
                log.Error("TCG decks.json invalid, using bundled lineup: "+ex.Message);
                pool.SetDecks(new DeckList { decks=ReserveDecks.Create() });
            }
            catalog.Clear();
            catalog.Add(Market.Pack, null);
            catalog.Add(Market.Pack151, null);
            catalog.Add(Market.PremiumPack, null);
            catalog.Add(Market.SrPack, null);
            try { LoadExpansions(slots); }
            catch (Exception ex) { log.Warning("TCG expansion discovery interrupted: " + ex); }
            foreach (var expansion in expansions.Values)
            {
                try
                {
                    string json = expansion.Read?.Invoke("battle_effects.json");
                    if (string.IsNullOrWhiteSpace(json)) json = expansion.Read?.Invoke("Data/battle_effects.json");
                    if (!string.IsNullOrWhiteSpace(json))
                        EffectCatalog.RegisterPackEffects(expansion.Id, json);
                }
                catch (Exception ex) { log.Warning("TCG expansion effects " + expansion.Id + ": " + ex.Message); }
            }
            foreach (Card card in pool.Cards) catalog.Add(Market.Prefix + card.Id, card);
            if (TypeHelper.MAJOR_TYPES_LIST != null && !TypeHelper.MAJOR_TYPES_LIST.Contains(Category))
                TypeHelper.MAJOR_TYPES_LIST.Add(Category);
            Active = this;
            RegisterArena();
            RegisterLuckyCardLoot();
            ModHook.OnGameLoadedInit += ResetSession;
            ModHook.OnGameLoadedLate += StartMarket;
            ModHook.OnGoingSleepEarly += FinishDay;
            ModHook.OnWakingUpLate += StartMarket;
            ModHook.OnGenerateCustomerVeryLate += Schedule;
            ModHook.OnCreateTooltipLate += AppendCardTooltip;
            ModHelper.AddDebugFunction(id, ModHelper.DEBUG_CATEGORY_COMMAND, "TCG Pack Preview",
                () => log.Log(string.Join(" | ", Array.ConvertAll(pool.Draw(random), c => c.ToString()))));
            ModHelper.AddDebugFunction(id, ModHelper.DEBUG_CATEGORY_SPAWN, "TCG Packs", () => DebugWindow(true));
            ModHelper.AddDebugFunction(id, ModHelper.DEBUG_CATEGORY_SPAWN, "TCG Cards", () => DebugWindow(false));
            ModHelper.AddDebugFunction(id, ModHelper.DEBUG_CATEGORY_COMMAND, "TCG Audit", Audit);
            ModHelper.AddDebugFunction(id, ModHelper.DEBUG_CATEGORY_COMMAND, "TCG Weekly", ShowLeague);
            ModHelper.AddDebugFunction(id, ModHelper.DEBUG_CATEGORY_COMMAND, "Reset Intro Album", ResetBinder);
            ModHelper.AddDebugFunction(id, ModHelper.DEBUG_CATEGORY_COMMAND, "TCG Open Packs", DebugOpenPack);
            ModHelper.AddDebugFunction(id, ModHelper.DEBUG_CATEGORY_COMMAND, "TCG Album", () => OpenBook(Books(EmporiumEntry.Instance).FirstOrDefault()));
            ModHelper.AddDebugFunction(id, ModHelper.DEBUG_CATEGORY_COMMAND, "TCG Reload Art", () =>
            {
                ClearPresentation();
                art.Clear();
                RefreshCovers(ModLoader.Mods.Find(m=>m.Manifest.ID==id));
                if(EmporiumEntry.Instance!=null) RefreshOpenAlbum();
            });
            ModHelper.AddDebugFunction(id, ModHelper.DEBUG_CATEGORY_COMMAND, "TCG FX Preview", PreviewEffects);
            ModHelper.AddDebugFunction(id, ModHelper.DEBUG_CATEGORY_COMMAND, "TCG Next Monday", Advance);
            foreach (Role role in Enum.GetValues(typeof(Role)))
            {
                Role selected = role;
                ModHelper.AddDebugFunction(id, ModHelper.DEBUG_CATEGORY_SPAWN, "TCG " + Visit.Title(selected),
                    () => ForceVisit(selected));
            }
            log.Log($"TCG ready: {pool.Count} cards + {3+expansions.Count} boosters + 1 album | temp_test_mode={tempTestMode} | merchant={MerchantPrice} | decks={pool.Decks.Length}");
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
            ModHelper.RemoveAfterhourEvents(id);
            ModHelper.RemoveAfterhourLocations(id);
            favorRegistered = false;
            premiumFavorRegistered = false;
            if (PlayerStore.HasInstance && PlayerStore.Instance.storeService != null)
                PlayerStore.Instance.storeService.RemoveAll(s => s != null && s.id == PremiumMerchantServiceId);
            LocalizationSettings.SelectedLocaleChanged -= LoadLanguage;
            LocalizationManager.Reset();
            PtcgFoil.Release();
            art.Clear();
            pool = null;
            sv2aPool = null;
            expansions.Clear();
            art.Expansions.Clear();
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
            directory.Add(BoxId,CreateBox);
            directory.Add(PrizeId,()=>ConfigurePrize(ItemDirectory.CreateEmptyItem(PrizeId)
                .SetSpriteAndShapeFromMod(id,"tcg_notice")));
            directory.Add(BinderId, () => ConfigureBinder(ItemDirectory.CreateEmptyItem(BinderId)
                .SetSpriteAndShapeFromMod(id, "album")));
            directory.Add(Market.FoilToken, () => ConfigureFoilToken(ItemDirectory.CreateEmptyItem(Market.FoilToken)
                .SetSpriteAndShapeFromMod(id, "foil_token")));
            directory.Add(Market.LuckyCard, () => ConfigureLuckyCard(ItemDirectory.CreateEmptyItem(Market.LuckyCard)
                .SetSpriteAndShapeFromMod(id, "lucky_card")));
            directory.Add(BattlerBackId, () => ConfigureBattlerBack(ItemDirectory.CreateEmptyItem(BattlerBackId)
                .SetSpriteAndShapeFromMod(id, "card_back")));
            foreach (var pair in catalog) directory.Add(pair.Key, () => Make(pair.Key, pair.Value));
        }

        private GameItem Make(string key, Card card)
        {
            var item = ItemDirectory.CreateEmptyItem(key);
            if (card == null)
                item.SetSpriteAndShapeFromMod(id, expansions.TryGetValue(key,out var dlc) ? dlc.Skin
                    : key == Market.PremiumPack ? "premium_pack"
                    : key == Market.SrPack ? "sr_pack"
                    : key == Market.Pack151 ? "pack_01" : "pack_02");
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
            if (expansions.TryGetValue(pack.identifier,out var dlc)) return dlc.Skin;
            if (pack.identifier == Market.PremiumPack) return "premium_pack";
            if (pack.identifier == Market.SrPack) return "sr_pack";
            if (pack.identifier == Market.Pack151) return "pack_01";
            string s = pack.ReadTagString(PackSkinTag);
            return string.IsNullOrEmpty(s) ? "pack_02" : s;
        }

        internal GameItem Configure(GameItem item, Card card)
        {
            item.SetStack(1);
            item.mayStackItemFunc = (a, b) => false;
            item.SetType(Category);
            item.SetGameItemType(Category);
            if(card!=null && CardPool.Rank(card)>=5) item.SetGameItemType(TypeHelper.LUXURY_ITEM);
            CardPackShape(item);
            if (card == null)
            {
                item.mayActivateSlotItemFunc = (p, inv, slot) => CanOpen(p);
                item.canActivateSlotItemFunc = item.mayActivateSlotItemFunc;
                item.onActivateSlotItemFunc = (p, inv, slot) => Tear(p);
            }
            else
            {
                CommonTooltipHelper.AddUniqueTypeTooltip(item, L.Grade(card.Rarity));
                item.mayActivateSlotItemFunc = (c, inv, slot) => enabled && playing == null;
                item.canActivateSlotItemFunc = item.mayActivateSlotItemFunc;
                item.onActivateSlotItemFunc = (c, inv, slot) => ShowCardZoom(card);
            }
            item.onLoaded = restored =>
            {
                CardPackShape(restored);
                if (card != null)
                {
                    restored.SetSprite(id, EnsureCardItemSprite(card));
                    CommonTooltipHelper.AddUniqueTypeTooltip(restored, L.Grade(card.Rarity));
                }
                else
                {
                    if (expansions.TryGetValue(restored.identifier,out var dlc)) restored.SetSprite(id,dlc.Skin);
                    else if (restored.identifier == Market.PremiumPack)
                        restored.SetSprite(id, "premium_pack");
                    else if (restored.identifier == Market.SrPack)
                        restored.SetSprite(id, "sr_pack");
                    else if (restored.identifier == Market.Pack151)
                        restored.SetSprite(id, "pack_01");
                    else
                    {
                        string skin = restored.ReadTagString(PackSkinTag);
                        restored.SetSprite(id, string.IsNullOrEmpty(skin) ? "pack_02" : skin);
                    }
                }
                restored.SetGameItemType(Category);
                if(card!=null && CardPool.Rank(card)>=5) restored.SetGameItemType(TypeHelper.LUXURY_ITEM);
                Refresh(restored, card);
            };
            Refresh(item, card);
            return item;
        }

        private void Refresh(GameItem item, Card card)
        {
            bool isPremiumPack = card == null && item.identifier == Market.PremiumPack;
            bool isSrPack = card == null && item.identifier == Market.SrPack;
            bool isPack151 = card == null && item.identifier == Market.Pack151;
            string pack151Title = LocalizationManager.Language?.StartsWith("zh", StringComparison.Ordinal) == true
                ? "宝可梦卡牌151 补充包" : "Pokemon Card 151 Booster";
            item.name = expansions.TryGetValue(item.identifier,out var dlc) ? dlc.Title
                : isPack151 ? pack151Title
                : isSrPack ? L.Ui("Entry.srPack")
                : card == null ? L.Ui(isPremiumPack ? "Entry.premiumPack" : "Entry.pack") : card.DisplayName;
            int day = StoreStation.GetDayCounter();
            if (league != null && day >= 1)
            {
                int effectiveDay = day + league.offset;
                int weekNum = 1 + (effectiveDay - 1) / 7;
                if (effectiveDay >= 1 && (league.current == null || league.current.number != weekNum))
                    league.Sync(effectiveDay, false, pool);
            }
            var status = card == null ? Status.Normal : league.StatusOf(card,pool);
            int premium = market.Premium(status);
            int price = isSrPack ? Market.SrPackPrice
                : isPremiumPack
                ? (premiumPackConfig?.referencePrice > 0 ? premiumPackConfig.referencePrice : 25000)
                : market.Price(card, premium);
            item.ModifyTag(DayTag, state => state.Enable().SetInt(day), false);
            item.ModifyTag(PremiumTag, state => state.Enable().SetInt(premium), false);
            item.ModifyTag(PriceTag, state => state.Enable().SetInt(price), false);
            if (card != null && CardPool.Rank(card) >= 2) item.EnableTag(RarePlusTag);
            else if (item.IsTag(RarePlusTag)) item.DisableTag(RarePlusTag);
            if (card == null) item.SetValue(price);
            else AnchorCard(item, card);
            if (card == null)
            {
                item.shortDescription = isSrPack ? L.Ui("Entry.srPackHelp")
                    : L.Ui(isPremiumPack ? "Entry.premiumPackHelp" : "Entry.packHelp");
                item.flavorText = "";
                if (isPremiumPack)
                    CommonTooltipHelper.AddUniqueTypeTooltip(item, L.Ui("Entry.premiumPackTag"));
                if (isSrPack)
                    CommonTooltipHelper.AddUniqueTypeTooltip(item, L.Ui("Entry.srPackTag"));
            }
            else
            {
                string trend = CardTooltip.TrendTag(status);
                CommonTooltipHelper.AddUniqueTypeTooltip(item, trend != null ? $"{L.Grade(card.Rarity)} · {trend}" : L.Grade(card.Rarity));
                item.shortDescription = "";
                item.flavorText = card.Description ?? "";
            }
        }

        // Vanilla GetBaseValue reads unitValue. SaveManager persists both fields.
        private static void AnchorCard(GameItem item, Card card)
        {
            if (item.unitValue != card.BasePrice) item.SetValue(card.BasePrice);
            if (item.unitBaseValue != card.BasePrice) item.unitBaseValue = card.BasePrice;
        }

        private static Card PhysicalCard(GameItem item)
        {
            if (Active == null || item?.identifier == null ||
                !Active.catalog.TryGetValue(item.identifier, out var card) || card == null) return null;
            AnchorCard(item, card);
            return card;
        }

        [HarmonyPatch(typeof(GameItem), nameof(GameItem.GetBaseValue))]
        internal static class CardBaseValue
        {
            internal static bool Prefix(GameItem __instance, ref long __result)
            {
                if (Active?.IsCommitteeFaceDown(__instance) == true)
                {
                    __result = 0;
                    return false;
                }
                var card = PhysicalCard(__instance);
                if (card == null) return true;
                __result = card.BasePrice;
                return false;
            }
        }

        // Shared by GetCurrentValue, GetRefreshedValue and GetNegociatedValue.
        // Supply the rounded league price once, before vanilla events and buyer modifiers.
        [HarmonyPatch(typeof(GameItem), "ComposeItemValue")]
        internal static class CardEstimate
        {
            internal static void Prefix(GameItem __instance, ref long __0)
            {
                if (Active?.IsCommitteeFaceDown(__instance) == true)
                {
                    __0 = 0;
                    return;
                }
                var card = PhysicalCard(__instance);
                if (card == null) return;
                var status = Active.league.StatusOf(card, Active.pool);
                __0 = Active.market.Price(card, Active.market.Premium(status));
            }
        }

        private void AppendCardTooltip(RichTextBuilder builder, GameItem item)
        {
            if (builder == null || item?.identifier == null) return;
            if (IsCommitteeFaceDown(item))
                return;
            if (item.identifier == Market.LuckyCard)
            {
                int opened = ModHelper.GetModDataInt(id, LuckyCountKey, 0);
                builder.AddLine(L.F("BatchOpen.opened", opened), true, RenderHandler.ColorPalette.VeryLightGray);
                return;
            }
            if(item.identifier==BoxId)
            {
                if(item.IsTag(NpcPreviewTag))
                {
                    string title=string.IsNullOrEmpty(item.name)?L.Ui("TournamentEntry.box"):item.name;
                    int shown=GridOf(item)?.childItems.Count ?? 0;
                    builder.AddLine($"{title} · {shown}/20",true,RenderHandler.ColorPalette.LightCyan);
                    return;
                }
                foreach(var line in DeckLines(Contents(item)))
                    builder.AddLine(line.text,true,line.bad?RenderHandler.ColorPalette.LightRed:RenderHandler.ColorPalette.VeryLightGray);
                return;
            }
            if (catalog.TryGetValue(item.identifier, out Card card) && card != null)
                CardTooltip.AppendEntityLines(builder, card, league.StatusOf(card,pool));
        }
        private void Audit()
        {
            var client = PlayerStore.Instance.currentClientInstance?.GetClientBlueprint();
            if (client != null && profiles.TryGetValue(client, out var visit))
                log.Log($"TCG {visit.Name} budget={client.GetBudget()} favorite={visit.favorite}");
            int count = 0;
            foreach (var item in EmporiumEntry.Instance.GetAllItems())
            {
                if (item?.identifier == null || !catalog.ContainsKey(item.identifier)) continue;
                count++;
                log.Log($"{item.identifier} owned={GeneralHelper.IsItemOwned(item)} card={item.IsGameItemType(Category)} " +
                    $"day={item.GetTagReadonly(DayTag).GetInt()} bp={item.GetTagReadonly(PremiumTag).GetInt()} price={item.GetTagReadonly(PriceTag).GetInt()} unit={item.unitValue} offer={item.GetNegociatedValue()}");
            }
            log.Log($"TCG audit: {count} items");
        }

        private static List<GameItem> MarketItems(EmporiumEntry emp)
        {
            var all = new List<GameItem>(emp.GetAllItems());
            if (emp.backInvinvElementCounter != null)
                GraphUtils.CollectAllChildrenType(emp.backInvinvElementCounter, all);
            if (emp.bazarLeftinvElement != null)
                GraphUtils.CollectAllChildrenType(emp.bazarLeftinvElement, all);
            if (emp.swapBufferElement != null)
                GraphUtils.CollectAllChildrenType(emp.swapBufferElement, all);

            return all;
        }

        private void RefreshMarket()
        {
            var emp = EmporiumEntry.Instance;
            if (emp == null) return;
            var all = MarketItems(emp);
            var visited = new HashSet<GameItem>();
            int cardCount = 0;
            int trendCount = 0;
            foreach (var item in all)
            {
                if (item == null || !visited.Add(item) || item.identifier == null) continue;
                if (catalog.TryGetValue(item.identifier, out Card card))
                {
                    Refresh(item, card);
                    if (card != null)
                    {
                        cardCount++;
                        if (league.StatusOf(card,pool) != Status.Normal) trendCount++;
                    }
                }
            }
            RefreshOpenAlbum();
            log.Log($"TCG 行情刷新完成：实体卡 {cardCount} 张（含赛事标签 {trendCount} 张），宝可梦卡册估值 {AllBooksValue()}");
        }
    }

    [HarmonyPatch(typeof(TypeHelper), nameof(TypeHelper.GetTypeDisplayName))]
    internal static class CardTypeName
    {
        private static bool Prefix(string __0, ref string __result)
        {
            if (__0 != Entry.Category) return true;
            __result = L.Ui("Entry.category");
            return false;
        }
    }
}

