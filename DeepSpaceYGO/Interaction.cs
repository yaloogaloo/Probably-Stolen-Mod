using System;
using System.Collections.Generic;
using System.Linq;

namespace DeepSpaceYGO
{
    public sealed partial class Entry
    {
        private const string WindowId = "deep_space_ygo.open";
        private bool busy;

        private bool CanOpen(GameItem item) => enabled && !busy && playing==null && Eligible(item);

        private static void CardPackShape(GameItem item) =>
            item.SetShape(new GridShapeBuilder(2, 3).SetDataFill(1).Build());

        private static bool IsDisallowedPackContainer(GameInventory inv, EmporiumEntry store) =>
            inv == null || store == null ||
            inv == store.trashInvElement || inv == store.trashcanInvElement ||
            inv == store.drainInvElement || inv == store.soldElement ||
            inv == store.hiddenElement || inv == store.responseInventory ||
            inv == store.responseInventoryClosable;

        internal static bool IsPackItem(GameItem item) =>
            item != null && item.identifier == Market.Pack;

        internal static bool EligibleAt(GameItem item, GameInventory bag, GameInventory counter) =>
            item?.identifier == Market.Pack && item.unitCount == 1 && item.parentInventory != null &&
            (item.parentInventory == bag || item.parentInventory == counter) &&
            GeneralHelper.IsItemEffectivelyOwned(item) && item.MayRemove();

        private static bool Eligible(GameItem item)
        {
            var store = EmporiumEntry.Instance;
            if (store == null || item == null || item.identifier != Market.Pack || item.unitCount != 1)
                return false;
            if (IsDisallowedPackContainer(item.parentInventory, store))
                return false;
            return GeneralHelper.IsItemEffectivelyOwned(item) && item.MayRemove();
        }

        private static IEnumerable<GameItem> Packs()
        {
            var store = EmporiumEntry.Instance;
            if (store == null) yield break;
            foreach (var inv in new GameInventory[] {
                store.frontInvinvElement, store.backInvinvElement, store.backInvinvElementCounter,
                store.invElement, store.showcaseElement, store.bazarLeftinvElement,
                store.afterhourInventory, store.stashHolderElement
            })
                if (inv != null) foreach (var item in inv.childItems)
                    if (Eligible(item)) yield return item;
        }

        private void DebugOpenPack()
        {
            if(!PlayerStore.HasInstance || playing!=null || busy) return;
            var pack=Packs().FirstOrDefault();
            if(pack==null) log.Log("YGO Open Packs: no eligible pack");
            else Tear(pack);
        }

        private static CustomUIBuilder Panel(string title) =>
            CustomUIManager.Window(WindowId, title, CustomUIManager.LAYER_PAPER)
                .SetSize(390, 330).Center().SetDraggable(true).SetCloseOnEscape(true);

        private static void Close() => CustomUIManager.Instance.CloseWindow(WindowId);

        private void Report(string message)
        {
            log.Log(message);
            Panel("YGO 提示").AddLabel(message).AddButton("关闭", Close).Show();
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

        internal bool PlacePhysicalCard(Card card, List<GameItem> staged)
        {
            if (card == null || staged == null) return false;
            var store = EmporiumEntry.Instance;
            if (store == null) return false;
            string key = Market.Prefix + card.Id;
            var item = ModHelper.SpawnItem(key);
            if (item == null) return false;
            if (item.identifier != key) { item.Destroy(); return false; }
            Configure(item, card);
            ModHelper.SetItemOwnerShip(item, true);
            foreach (var target in PhysicalCardTargets(store, MapUIManager.Instance != null && MapUIManager.Instance.isOutside))
            {
                if (!PlaceOwnedIn(target, item)) continue;
                staged.Add(item);
                return true;
            }
            if (PlayerStore.HasInstance &&
                PlayerStore.Instance.TryAddDirectSellingItemToTable(item, true, false, true, 0) &&
                item.parentInventory != null && GeneralHelper.IsItemEffectivelyOwned(item))
            {
                staged.Add(item);
                return true;
            }
            if (item.parentInventory == null) item.Destroy();
            return false;
        }

        internal bool PlaceCardToBagOrCounter(Card card)
        {
            var staged = new List<GameItem>();
            return PlacePhysicalCard(card, staged);
        }

        internal GameItem PlaceSettledCard(Card card)
        {
            var staged = new List<GameItem>();
            return PlacePhysicalCard(card, staged) && staged.Count > 0 ? staged[staged.Count - 1] : null;
        }

        private Card[] DrawOpening() =>
            PrintIssue.AssignPack(pool.DrawWithLuck(random,HealthData.GetLuck(),market,league), random);

        private Card[] DrawLuckyOpening()
        {
            float mult = LoadLuckyReward().ActiveMult;
            return PrintIssue.AssignPack(
                pool.DrawWithLuck(random, HealthData.GetLuck(), market, league, mult), random, mult);
        }

        private Batch Deliver(GameItem selected, int limit)
        {
            if (!enabled || busy || !Eligible(selected)) { Report("卡包已移走或已锁定。"); return null; }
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
                    if (!Eligible(pack)) { reason = "物品状态变化，已停止。"; break; }
                    var draw = DrawOpening();
                    if (!Delivery.TryPack(draw, (c, items) => PlaceOwned(Market.Prefix + c.Id, false, items, c),
                        () => Consume(pack), (GameItem item) => item.Destroy()))
                    {
                        reason = "空间不足或放置失败，未消耗本包。";
                        break;
                    }
                    results.AddRange(draw);
                }
            }
            catch (Exception ex)
            {
                log.Error(ex.ToString());
                reason = "开包已停止，请查看 F8。";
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

        private bool PlaceOwned(string key, bool counter, List<GameItem> staged, Card printed = null)
        {
            var target = counter ? EmporiumEntry.Instance.frontInvinvElement : EmporiumEntry.Instance.invElement;
            if (target == null || target.IsInsertLocked() || !target.HasFreeCell()) return false;
            var item = ModHelper.SpawnItem(key);
            if (item == null) return false;
            staged.Add(item);
            if (item.identifier != key) return false;
            if (printed != null) Configure(item, printed);
            ModHelper.SetItemOwnerShip(item, true);
            if (counter) ModHelper.MoveItemToFrontCounter(item);
            else ModHelper.MoveItemToInventory(item);
            return item.parentInventory == target && target.childItems != null && target.childItems.Contains(item);
        }

        private void DebugWindow(bool packs)
        {
            string quantity = "1", cardId = "";
            int destination = 0;
            var panel = Panel(packs ? "生成 YGO 卡包" : "生成 YGO 单卡");
            if (!packs) panel.AddInput("card_id，例如 ygo_001，留空随机", "", s => cardId = s, onTyping: s => cardId = s);
            panel.AddInput("数量", quantity, s => quantity = s, onTyping: s => quantity = s)
                .AddDropdown(new[] { "玩家背包", "前柜台（玩家所有）", "当前卖家供货（原生交易）" }, 0, i => destination = i)
                .AddButton("生成", () => Spawn(packs, cardId.Trim(), quantity, destination))
                .AddButton("取消", Close).Show();
        }

        private void Spawn(bool packs, string cardId, string quantity, int destination)
        {
            if (!enabled || busy || EmporiumEntry.Instance == null || !PlayerStore.HasInstance) return;
            if (!int.TryParse(quantity, out int count) || count < 1 || count > 100)
            { Report("每次请输入 1 至 100。"); return; }
            var card = pool.Find(cardId);
            if (!packs && cardId.Length > 0 && card == null) { Report("找不到该 card_id。"); return; }
            var store = PlayerStore.Instance;
            if (destination == 2 && store.currentClientInstance?.GetClientBlueprint()?.IsClientSelling() != true)
            { Report("请等到有顾客来出售商品。"); return; }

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
            Report($"生成 {done}/{count} 件。" + (done < count ? "剩余商品未能放入目标位置。" : ""));
        }
    }
}

