using System;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace DeepSpaceTCG
{
    public sealed partial class Entry
    {
        private const string LeagueKey = "league.v1";

        private const string WeeklyId = "deep_space_tcg.weekly";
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
            league = new League();
        }

        private void StartMarket()
        {
            string json = ModHelper.GetModData(id, LeagueKey, "");
            league = string.IsNullOrEmpty(json) ? new League { seed = random.Next() } :
                Newtonsoft.Json.JsonConvert.DeserializeObject<League>(json) ?? new League { seed=random.Next() };
            if (league.result?.number == 0) league.result = null;
            if (league.current?.number == 0) league.current = null;
            if (league.agenda?.day != Today) profiles.Clear();
            league.ConvertPrepayment(Today);
            league.Sync(Today, false, pool);
            PayAndSave();
            RegisterWildeFavor();
            RegisterPremiumMerchantFavor();
            EnsurePremiumMerchantService();
            LoadAlbum();
            SyncExistingCommissions();
            RetryDelivery();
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
        }

        private void FinishDay()
        {
            if (league.current == null) StartMarket();
            Remember(Holdings());
            ClearPresentation();
            league.Sync(Today, true, pool);
            PayAndSave();
            profiles.Clear();
            ResetTournamentUI();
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

        private string CardName(string key) => pool.Find(key)?.DisplayName ?? key;
        private string Core(Player p) => CardName(p.deck.OrderByDescending(k => CardPool.Rank(pool.Find(k))).First());
        private string ShownDeck(Player p)
        {
            string name=p.deckName ?? Core(p);
            return name=="自组参赛卡组" ? L.Ui("League.playerDeck") : L.Deck(name);
        }

        private void Bet(int week, int choice, string amount)
        {
            if (!enabled || league.current?.number != week || !int.TryParse(amount, out int stake) ||
                league.outstanding != 0 || !league.current.PlaceBet(Today, choice, stake, PlayerStore.Instance.GetCash()))
            {
                ShowLeague(L.Ui("LeagueIntegration.invalid"));
                return;
            }
            ModHelper.AddCredit(-stake, false);
            SaveLeague();
            ShowLeague(L.Ui("LeagueIntegration.paid"));
        }

        private void ShowLeague() => ShowLeague("");
        private void ShowLeague(string note)
        {
            if (league.current == null || league.agenda == null) { Report(L.Ui("LeagueIntegration.enter")); return; }
            var week = league.current;
            int weekday = (Today - 1) % 7;
            var window = CustomUIManager.Window(WeeklyId, L.F("LeagueIntegration.title",week.number,L.Ui("day."+weekday)),
                CustomUIManager.LAYER_PAPER).SetSize(580, 470).Center().SetDraggable(true).SetCloseOnEscape(true)
                .BeginScroll(365);
            if (note.Length > 0) window.AddLabel(note);
            var result = league.result;
            window.AddHeader(L.Ui("LeagueIntegration.results"));
            if (result == null) window.AddLabel(L.Ui("LeagueIntegration.awaiting"));
            else
            {
                int total = result.order.Length;
                for (int rank = 0; rank < total; rank++)
                {
                    int idx = result.order[rank];
                    var player = result.players[idx];
                    string record = (result.wins != null && idx < result.wins.Length)
                        ? L.F("LeagueIntegration.record",result.wins[idx],total - 1 - result.wins[idx]) : "";
                    window.AddLabel($"{rank+1}   {LocalizationManager.PlayerName(player.name)}{record}   ·   {ShownDeck(player)}");
                    if (rank == 0 || rank == total - 1)
                        window.AddLabel((rank==0?L.Ui("LeagueIntegration.winner"):L.Ui("LeagueIntegration.last"))+
                            (string.IsNullOrEmpty(player.summary)?string.Join("、",player.deck.Select(CardName)):L.Deck(player.summary)));
                }
                if (result.stake > 0) window.AddLabel(L.F("LeagueIntegration.bet",result.stake,result.paid));
            }
            window.AddHeader(L.Ui("LeagueIntegration.rules"));
            window.AddLabel(L.Ui("LeagueIntegration.format"));
            void Listing(Status status, string label)
            {
                var names = pool.Cards.Where(c => league.StatusOf(c,pool) == status).Select(c => c.DisplayName).Distinct().ToArray();
                window.AddLabel($"{label}  ×{market.Premium(status)/10000m:0.0#}    " +
                    (names.Length == 0 ? L.Ui("LeagueIntegration.empty") : string.Join("、", names)));
            }
            if(result?.banned?.Length>0) Listing(Status.Banned,L.Ui("LeagueIntegration.bans"));
            window.AddHeader(L.Ui("LeagueIntegration.market"));
            Listing(Status.Hot, L.Ui("LeagueIntegration.hot"));
            Listing(Status.Cold, L.Ui("LeagueIntegration.cold"));
            window.AddHeader(L.Ui("LeagueIntegration.next"));
            window.AddLabel(L.Ui("LeagueIntegration.cutoff"));
            bool open = weekday < 5 && week.stake == 0 && !week.Settled;
            string amount = "10";
            if (open) window.AddInput(L.Ui("LeagueIntegration.amount"), amount, v => amount = v, onTyping: v => amount = v);
            else window.AddLabel(week.stake > 0 ? L.F("LeagueIntegration.placed",LocalizationManager.PlayerName(week.players[week.pick].name),week.stake) : L.Ui("LeagueIntegration.closed"));
            for (int i = 0; i < week.players.Length; i++)
            {
                int choice = i;
                var p = week.players[i];
                string text = $"{LocalizationManager.PlayerName(p.name)}    {ShownDeck(p)}    ×{Week.Odds}";
                if (open) window.AddButton(L.Ui("LeagueIntegration.betButton") + text, () => Bet(week.number, choice, amount));
                else window.AddLabel(text);
                window.AddLabel(L.F("LeagueIntegration.strength",L.Deck(p.archetype),p.weight,L.Deck(p.summary)));
            }
            window.AddHeader(L.Ui("LeagueIntegration.news"));
            window.AddLabel(L.Ui("LeagueIntegration.today") + (league.agenda.visits.Length==0?L.Ui("LeagueIntegration.empty"):string.Join("、", league.agenda.visits.Select(v => v.Name))));
            window.AddLabel(league.agenda.visits.Any(v => v.role == Role.Merchant)
                ? dialogues.weekly_merchant_here : dialogues.weekly_merchant_away);
            window.AddLabel(tempTestMode ? L.F("LeagueIntegration.test",MerchantPrice) :
                L.F("LeagueIntegration.price",market.PackPrice));
            window.End().BeginRow()
                .AddButton(L.Ui("LeagueIntegration.close"), () => CustomUIManager.Instance.CloseWindow(WeeklyId)).End().Show();
        }

        [HarmonyPatch(typeof(EmporiumEntry), "Update")]
        private static class WeeklyKey
        {
            private static void Postfix()
            {
                if (Active == null || !PlayerStore.HasInstance) return;
                Active.TickBooks();
                Active.TickPresentation();
                Active.TickTournament();
                Active.TickBattlerReveal();
                Active.TickCommittee();
                Active.RetryNotice();
                if (Active.pendingBinder) Active.TryGiveBinder();
                if (Active.playing!=null || KeyBindHelper.SuppressHotkeys) return;
                if (!(Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl))) return;
                if (Input.GetKeyDown(KeyCode.J)) Active.ShowLeague();
            }
        }
    }
}
