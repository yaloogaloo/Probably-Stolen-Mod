using System;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace DeepSpaceYGO
{
    public sealed partial class Entry
    {
        private const string LeagueKey = "ygo_league.v1";

        private const string WeeklyId = "deep_space_ygo.weekly";
        private int Today => StoreStation.GetDayCounter() + league.offset;
        private void SaveLeague() => ModHelper.SetModData(id, LeagueKey, Newtonsoft.Json.JsonConvert.SerializeObject(league));
        private void ResetSession()
        {
            pendingBinder=false;
            ClearPresentation(settle:false); // Never carry a reveal into another save.
            art.Clear(keepPacks:true);
            opened=null;
            awaitingBook=false;
            nextBookCheck=0;
            discovery.Restore("");
            filter=new Album.Filter();
            profiles.Clear();
            ResetTournamentUI();
            tournamentDeck.Clear();
            league = new League();
            league.BindBans(bans);
        }

        private void StartMarket()
        {
            string json = ModHelper.GetModData(id, LeagueKey, "");
            league = string.IsNullOrEmpty(json) ? new League { seed = random.Next() } :
                Newtonsoft.Json.JsonConvert.DeserializeObject<League>(json) ?? new League { seed=random.Next() };
            if (league.result?.number == 0) league.result = null;
            if (league.current?.number == 0) league.current = null;
            if (league.agenda?.day != Today) profiles.Clear();
            league.BindBans(bans);
            league.Sync(Today, false, pool, archetypes);
            PreheatFoil();
            BindKaibaSprite();
            BindYumaSprite();
            BindYugiSprite();
            PayAndSave();
            RegisterWildeFavor();
            LoadAlbum();
            LoadTournamentDeck();
            RefreshMarket();
            // An old save may restore a queue without a TCG agenda or GenerateClient.
            var player=PlayerStore.HasInstance ? PlayerStore.Instance : null;
            var manager=player?.storeClientManager;
            var queue=manager?.GetClientStack();
            if(queue!=null && (queue.Count>0 || player.storeState==PlayerStore.StoreState.OPEN))
            {
                ProtectRent(queue,RentClosed(queue));
                ArrangeIntro(manager);
            }
            else ResumeBinder();
            if (queue != null) RestoreProfiles(queue);
        }

        private void FinishDay()
        {
            if (league.current == null) StartMarket();
            Remember(Holdings());
            ClearPresentation();
            league.Sync(Today, true, pool, archetypes);
            PayAndSave();
            profiles.Clear();
            ResetTournamentUI();
            tournamentDeck.Clear();
        }

        private void PayAndSave()
        {
            int prize = league.outstanding;
            if (prize > 0 && (long)PlayerStore.Instance.GetCash() + prize <= int.MaxValue)
            {
                ModHelper.AddCredit(prize, false);
                league.outstanding = 0;
                log.Log($"周赛奖金已到账 {prize} Credits");
            }
            SaveLeague();
        }

        private void Advance()
        {
            if (league.current == null) StartMarket();
            league.NextMonday(StoreStation.GetDayCounter(), pool);
            PayAndSave();
            RefreshMarket();
            Schedule(PlayerStore.Instance.storeClientManager);
            RefreshOpenAlbum();
            ShowLeague();
        }

        private string CardName(string key) => pool.Find(key)?.Name ?? key;
        private string Core(Player p) => CardName(p.deck.OrderByDescending(k => CardPool.Rank(pool.Find(k))).First());
        private string ShownDeck(Player p)
        {
            string name=p.deckName ?? Core(p);
            return name=="自组参赛卡组" ? "自组卡组盒" : name;
        }

        private void Bet(int week, int choice, string amount)
        {
            if (!enabled || league.current?.number != week || !int.TryParse(amount, out int stake) ||
                league.outstanding != 0 || !league.current.PlaceBet(Today, choice, stake, PlayerStore.Instance.GetCash()))
            {
                ShowLeague("未下注，请检查余额、金额和截止日。");
                return;
            }
            ModHelper.AddCredit(-stake, false);
            SaveLeague();
            ShowLeague("已扣除本金，周日夜间结算。");
        }

        private void ShowLeague() => ShowLeague("");
        private void ShowLeague(string note)
        {
            if (league.current == null || league.agenda == null) { Report("进入店铺后查看周赛。"); return; }
            var week = league.current;
            int weekday = (Today - 1) % 7;
            var window = CustomUIManager.Window(WeeklyId, $"深空决斗场周刊    第 {week.number} 期 · 周{"一二三四五六日"[weekday]}",
                CustomUIManager.LAYER_PAPER).SetSize(580, 470).Center().SetDraggable(true).SetCloseOnEscape(true)
                .BeginScroll(365);
            if (note.Length > 0) window.AddLabel(note);
            var result = league.result;
            window.AddHeader("01   决斗大赛战报");
            if (result == null) window.AddLabel("创刊首战尚未结束，周日夜间开奖。");
            else
            {
                int total = result.order.Length;
                for (int rank = 0; rank < total; rank++)
                {
                    int idx = result.order[rank];
                    var player = result.players[idx];
                    string record = (result.wins != null && idx < result.wins.Length)
                        ? $"（{result.wins[idx]}胜{total - 1 - result.wins[idx]}负）" : "";
                    window.AddLabel($"{rank+1}   {player.name}{record}   ·   {ShownDeck(player)}");
                    if (rank == 0 || rank == total - 1)
                        window.AddLabel((rank==0?"冠军阵容   ":"垫底阵容   ")+
                            (string.IsNullOrEmpty(player.summary)?string.Join("、",player.deck.Select(CardName)):player.summary));
                }
                if (result.stake > 0) window.AddLabel($"上期下注 {result.stake}   奖金 {result.paid}");
            }
            window.AddHeader("02   本周赛制");
            window.AddLabel("本周行情按系列结算：热门系列 145%，冷门系列 50%。禁卡仍按原规则单独处理。");
            void Listing(Status status, string label)
            {
                var names = pool.Cards.Where(c => league.StatusOf(c,pool) == status).Select(c => c.Name).Distinct().ToArray();
                string summary = names.Length == 0
                    ? "暂无"
                    : (names.Length > 12 ? $"共 {names.Length} 种：{string.Join("、", names.Take(12))} 等" : string.Join("、", names));
                window.AddLabel($"{label}  ×{market.Premium(status)/10000m:0.0#}    {summary}");
            }
            if(result?.banned?.Length>0) Listing(Status.Banned,"上期禁卡");
            window.AddHeader("03   本周行情速览");
            if (result != null)
            {
                window.AddLabel("热门系列  ×1.45    " + SeriesLabel(result.hotSeries));
                window.AddLabel("冷门系列  ×0.50    " + SeriesLabel(result.coldSeries));
            }
            Listing(Status.Hot, "涨价榜 · 热门系列");
            Listing(Status.Cold, "跌价榜 · 冷门系列");
            window.AddHeader("04   下周预告 / 下注");
            window.AddLabel("本周日决出下期榜单。每周一注，周五截止，赔率含本金。");
            bool open = weekday < 5 && week.stake == 0 && !week.Settled;
            string amount = "10";
            if (open) window.AddInput("下注金额（Credits）", amount, v => amount = v, onTyping: v => amount = v);
            else window.AddLabel(week.stake > 0 ? $"已投 {week.players[week.pick].name}   {week.stake} Credits" : "已封盘");
            for (int i = 0; i < week.players.Length; i++)
            {
                int choice = i;
                var p = week.players[i];
                string text = $"{p.name}    {ShownDeck(p)}    ×{Week.Odds}";
                if (open) window.AddButton("下注  ·  " + text, () => Bet(week.number, choice, amount));
                else window.AddLabel(text);
                window.AddLabel($"{p.archetype}  ·  强度 {p.weight:0.00}   {p.summary}");
            }
            window.AddHeader("05   花边短讯");
            window.AddLabel("今日到店计划   " + (league.agenda.visits.Length==0?"暂无":string.Join("、", league.agenda.visits.Select(v => v.Name))));
            window.AddLabel(league.agenda.visits.Any(v => v.role == Role.Merchant)
                ? dialogues.weekly_merchant_here : dialogues.weekly_merchant_away);
            window.AddLabel(tempTestMode ? $"验收模式 · 商人每包 {MerchantPrice}，提高开包爆率。" :
                $"未拆封卡包固定市价 {market.PackPrice}，各类买家均收。");
            window.End().BeginRow().AddButton("收起周刊", () => CustomUIManager.Instance.CloseWindow(WeeklyId)).End().Show();
        }

        [HarmonyPatch(typeof(EmporiumEntry), "Update")]
        private static class WeeklyKey
        {
            private static void Postfix()
            {
                if (Active == null || !PlayerStore.HasInstance) return;
                Active.TickBooks();
                Active.TickPresentation();
                Active.UpdateWallSlot();
                Active.RetryNotice();
                if (Active.pendingBinder) Active.TryGiveBinder();
                if (Active.playing!=null || KeyBindHelper.SuppressHotkeys) return;
                if (!(Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl))) return;
                if (Input.GetKeyDown(KeyCode.J)) Active.ShowLeague();
            }
        }
    }
}
