using System;
using System.Collections.Generic;
using System.Linq;

namespace DeepSpaceTCG
{
    public sealed partial class Entry
    {
        private const string WindowId = "deep_space_tcg.open";
        private bool busy;

        private bool CanOpen(GameItem item) => enabled && !busy && playing==null && Eligible(item);

        private static void CardPackShape(GameItem item) =>
            item.SetShape(new GridShapeBuilder(2, 3).SetDataFill(1).Build());

        private static bool IsDisallowedPackContainer(GameInventory inv, EmporiumEntry store) =>
            inv == null || store == null ||
            inv == store.drainInvElement || inv == store.soldElement ||
            inv == store.hiddenElement || inv == store.responseInventory ||
            inv == store.responseInventoryClosable;

        internal static bool IsPackItem(GameItem item) =>
            item != null && (item.identifier == Market.Pack || item.identifier == Market.Pack151 || item.identifier == Market.PremiumPack ||
                item.identifier == Market.SrPack ||
                (item.identifier!=null && Active?.expansions.ContainsKey(item.identifier)==true));

        internal static bool EligibleAt(GameItem item, GameInventory bag, GameInventory counter) =>
            IsPackItem(item) && item.unitCount == 1 && item.parentInventory != null &&
            (item.parentInventory == bag || item.parentInventory == counter) &&
            GeneralHelper.IsItemEffectivelyOwned(item) && item.MayRemove();

        private static bool Eligible(GameItem item)
        {
            var store = EmporiumEntry.Instance;
            if (store == null || !IsPackItem(item) || item.unitCount != 1)
                return false;
            if (IsDisallowedPackContainer(item.parentInventory, store))
                return false;
            return GeneralHelper.IsItemEffectivelyOwned(item) && item.MayRemove();
        }

        private static IEnumerable<GameItem> Packs() =>
            PlayerItems(EmporiumEntry.Instance).Where(Eligible);

        private void DebugOpenPack()
        {
            if(!PlayerStore.HasInstance || playing!=null || busy) return;
            var pack=Packs().FirstOrDefault();
            if(pack==null) log.Log("TCG Open Packs: no eligible pack");
            else Tear(pack);
        }

        private static CustomUIBuilder Panel(string title) =>
            CustomUIManager.Window(WindowId, title, CustomUIManager.LAYER_PAPER)
                .SetSize(390, 330).Center().SetDraggable(true).SetCloseOnEscape(true);

        private static void Close() => CustomUIManager.Instance.CloseWindow(WindowId);

        private void Report(string message)
        {
            log.Log(message);
            Panel(L.Ui("Interaction.title")).AddLabel(message).AddButton(L.Ui("Interaction.close"), Close).Show();
        }

        internal static GameInventory[] PhysicalCardTargets(EmporiumEntry store, bool isOutside) =>
            store is null ? Array.Empty<GameInventory>() :
            isOutside
                ? new GameInventory[] { store.afterhourInventory, store.invElement, store.frontInvinvElement,
                    store.backInvinvElement, store.backInvinvElementCounter, store.stashHolderElement }
                : new GameInventory[] { store.invElement, store.frontInvinvElement,
                    store.backInvinvElement, store.backInvinvElementCounter, store.stashHolderElement };

        internal static bool PlaceOwnedIn(GameInventory target, GameItem item)
        {
            if (target == null || item == null || target.IsInsertLocked() || !GeneralHelper.MayPlayerInsertInto(target))
                return false;
            ModHelper.SetItemOwnerShip(item, true);
            GraphUtils.TryAcceptAll(target, item, -1);
            return item.parentInventory != null && GeneralHelper.IsItemEffectivelyOwned(item);
        }

        internal static bool PlacePhysicalCard(Card card, List<GameItem> staged, EmporiumEntry store,
            Func<string, GameItem> spawn, bool isOutside, Func<GameItem, bool> nativeOverflow)
        {
            if (card == null || staged == null || spawn == null) return false;
            string key = Market.Prefix + card.Id;
            var item = spawn(key);
            if (item == null) return false;
            if (item.identifier != key) { item.Destroy(); return false; }
            ModHelper.SetItemOwnerShip(item, true);
            foreach (var target in PhysicalCardTargets(store, isOutside))
            {
                if (PlaceOwnedIn(target, item))
                {
                    staged.Add(item);
                    return true;
                }
            }
            if (nativeOverflow != null && nativeOverflow(item))
            {
                staged.Add(item);
                return true;
            }
            if (item.parentInventory == null) item.Destroy();
            return false;
        }

        private static bool PlacePhysicalCard(Card card, List<GameItem> staged) =>
            PlacePhysicalCard(card, staged, EmporiumEntry.Instance, ModHelper.SpawnItem,
                MapUIManager.Instance != null && MapUIManager.Instance.isOutside,
                item => PlayerStore.HasInstance && PlayerStore.Instance.TryAddDirectSellingItemToTable(item, true, false, true, 0));

        internal const string PackCardsTag = "deep_space_tcg.pack_cards";
        private static int _sessionNormalPackCount = 0;
        private static readonly double[] MinorMilestoneMultipliers = { 1d, 1d, 1d, 1.3d, 1.5d, 1.8d, 2.0d, 2.0d };
        private static readonly double[] MajorMilestoneMultipliers = { 1d, 1d, 1d, 1.5d, 2.0d, 2.8d, 3.5d, 4.0d };

        private Card[] DrawOpening(GameItem pack = null)
        {
            bool isPremium = pack != null && pack.identifier == Market.PremiumPack;
            var drawPool = pack != null && expansions.TryGetValue(pack.identifier, out var dlc) ? dlc.Pool
                : (pack != null && pack.identifier == Market.Pack151 && sv2aPool != null ? sv2aPool : pool);
            int expectedCount = isPremium
                ? (premiumPackConfig?.cardsPerPack > 0 ? premiumPackConfig.cardsPerPack : 5)
                : 5;

            if (pack != null)
            {
                string saved = pack.ReadTagString(PackCardsTag);
                if (!string.IsNullOrWhiteSpace(saved))
                {
                    var parts = saved.Split(',');
                    if (parts.Length == expectedCount)
                    {
                        var restored = new Card[expectedCount];
                        bool valid = true;
                        for (int i = 0; i < expectedCount; i++)
                        {
                            var found = drawPool.Find(parts[i].Trim());
                            if(drawPool==pool && found?.Expansion!=null) found=null;
                            if (found == null) { valid = false; break; }
                            restored[i] = found;
                        }
                        if (valid) return restored;
                    }
                }
            }

            int luck = HealthData.GetLuck();
            Card[] drawn;
            if (pack != null && pack.identifier == Market.SrPack)
            {
                drawn = pool.DrawSrPack(random, luck);
            }
            else if (isPremium)
            {
                var weights = premiumPackConfig != null ? premiumPackConfig.ResolveGradeWeights()
                    : new[] { 0, 0, 3600, 3000, 2000, 1000, 300, 100 };
                drawn = pool.DrawIndependent(expectedCount, weights, random, luck);
            }
            else
            {
                _sessionNormalPackCount++;
                double[] milestone = null;
                if (_sessionNormalPackCount <= 10000)
                {
                    if (_sessionNormalPackCount % 1000 == 0) milestone = MajorMilestoneMultipliers;
                    else if (_sessionNormalPackCount % 100 == 0) milestone = MinorMilestoneMultipliers;
                }
                drawn = drawPool.DrawWithLuck(random, luck, market, league, milestone, pool);
            }

            if (pack != null && drawn != null && drawn.Length > 0)
            {
                string csv = string.Join(",", drawn.Select(c => c.Id));
                pack.ModifyTag(PackCardsTag, s => s.Enable().SetString(csv), false);
            }
            return drawn;
        }

        private Batch Deliver(GameItem selected, int limit)
        {
            if (!enabled || busy || !Eligible(selected)) { Report(L.Ui("Interaction.locked")); return null; }
            Remember(Holdings());
            busy = true;
            var results = new List<Card>();
            string reason = "";
            try
            {
                var packs = new List<GameItem> { selected };
                packs.AddRange(Packs().Where(p => p != selected).Take(limit - 1));
                foreach (var pack in packs)
                {
                    if (!Eligible(pack)) { reason = L.Ui("Interaction.changed"); break; }
                    var draw = DrawOpening(pack);
                    if (!Delivery.TryPack(draw, PlacePhysicalCard,
                        () => Consume(pack), (GameItem item) => item.Destroy()))
                    {
                        reason = L.Ui("Interaction.full");
                        break;
                    }
                    results.AddRange(draw);
                }
            }
            catch (Exception ex)
            {
                log.Error(ex.ToString());
                reason = L.Ui("Interaction.stopped");
            }
            finally { busy = false; }
            if (results.Count==0) { Report(reason); return null; }
            var fresh=Remember(results);
            return new Batch(results,fresh,reason);
        }

        private static bool Consume(GameItem pack)
        {
            if (!Eligible(pack)) return false;
            pack.Destroy();
            return pack.parentInventory == null;
        }

        private static bool PlaceOwned(string key, bool counter, List<GameItem> staged)
        {
            var target = counter ? EmporiumEntry.Instance.frontInvinvElement : EmporiumEntry.Instance.invElement;
            if (target == null || target.IsInsertLocked() || !target.HasFreeCell()) return false;
            var item = ModHelper.SpawnItem(key);
            if (item == null) return false;
            staged.Add(item);
            if (item.identifier != key) return false;
            ModHelper.SetItemOwnerShip(item, true);
            if (counter) ModHelper.MoveItemToFrontCounter(item);
            else ModHelper.MoveItemToInventory(item);
            return item.parentInventory == target && target.childItems != null && target.childItems.Contains(item);
        }

        private void DebugWindow(bool packs)
        {
            string quantity = "1", cardId = "";
            int destination = 0;
            var panel = Panel(packs ? L.Ui("Interaction.packs") : L.Ui("Interaction.cards"));
            if (!packs) panel.AddInput(L.Ui("Interaction.id"), "", s => cardId = s, onTyping: s => cardId = s);
            panel.AddInput(L.Ui("Interaction.quantity"), quantity, s => quantity = s, onTyping: s => quantity = s)
                .AddDropdown(new[] { L.Ui("Interaction.bag"), L.Ui("Interaction.counter"), L.Ui("Interaction.seller") }, 0, i => destination = i)
                .AddButton(L.Ui("Interaction.spawn"), () => Spawn(packs, cardId.Trim(), quantity, destination))
                .AddButton(L.Ui("Interaction.cancel"), Close).Show();
        }

        private void Spawn(bool packs, string cardId, string quantity, int destination)
        {
            if (!enabled || busy || EmporiumEntry.Instance == null || !PlayerStore.HasInstance) return;
            if (!int.TryParse(quantity, out int count) || count < 1 || count > 100)
            { Report(L.Ui("Interaction.range")); return; }
            var card = pool.Find(cardId);
            if (!packs && cardId.Length > 0 && card == null) { Report(L.Ui("Interaction.unknown")); return; }
            var store = PlayerStore.Instance;
            if (destination == 2 && store.currentClientInstance?.GetClientBlueprint()?.IsClientSelling() != true)
            { Report(L.Ui("Interaction.wait")); return; }

            int done = 0;
            for (; done < count; done++)
            {
                string key = packs ? Market.Pack : Market.Prefix + (card ?? pool.Cards[random.Next(pool.Count)]).Id;
                if (destination == 2)
                {
                    if (!store.TryAddDirectSellingItemToTable(key)) break;
                }
                else
                {
                    var staged = new List<GameItem>(1);
                    if (PlaceOwned(key, destination == 1, staged))
                    {
                        if (packs && staged.Count > 0)
                            SetPackSkin(staged[0], StarArt.PackSkins[random.Next(StarArt.PackSkins.Length)]);
                        continue;
                    }
                    foreach (var item in staged) item.Destroy();
                    break;
                }
            }
            if (!packs && destination != 2) Remember(Holdings());
            Report(L.F("Interaction.done",done,count) + (done < count ? L.Ui("Interaction.remaining") : ""));
        }
    }
}

