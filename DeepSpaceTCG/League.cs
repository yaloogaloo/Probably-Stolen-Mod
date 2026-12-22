using System;
using System.Linq;
using System.Collections.Generic;

namespace DeepSpaceTCG
{
    internal enum Status { Normal, Banned, Hot, Cold }

    [Serializable]
    internal sealed class DeckList
    {
        public Deck[] decks = Array.Empty<Deck>();
        public static DeckList Parse(string json)=>Newtonsoft.Json.JsonConvert.DeserializeObject<DeckList>(json);
        public Deck[] Validate(CardPool pool)
        {
            var seen=new HashSet<string>(StringComparer.Ordinal);
            if(decks==null || decks.Length<4) throw new FormatException("decks.json: at least four presets required");
            foreach(var d in decks)
            {
                if(d==null || string.IsNullOrWhiteSpace(d.deck_id) || !seen.Add(d.deck_id) ||
                   string.IsNullOrWhiteSpace(d.name) || string.IsNullOrWhiteSpace(d.archetype) ||
                   string.IsNullOrWhiteSpace(d.key_cards_summary) || !(d.tier_weight>0) || float.IsInfinity(d.tier_weight) ||
                   d.core_cards==null || d.core_cards.Length!=20 || d.core_cards.Any(k=>pool.Find(k)==null) ||
                   d.core_cards.Select(k=>pool.Find(k).Name).Distinct().Count()<12 ||
                   d.core_cards.GroupBy(k=>pool.Find(k).Name).Any(group=>group.Count()>2))
                    throw new FormatException("decks.json: invalid preset "+d?.deck_id);
            }
            foreach(var first in decks)
            foreach(var fourth in decks)
                if(first!=fourth && first.core_cards.Concat(fourth.core_cards).Select(k=>pool.Find(k).Name).Distinct().Count()<22)
                    throw new FormatException("Need 22 distinct names: "+fourth.deck_id+" vs "+first.deck_id);
            return decks;
        }
    }

    [Serializable]
    internal sealed class Deck
    {
        public string deck_id="",name="",archetype="",key_cards_summary="",source="";
        public string[] core_cards=Array.Empty<string>();
        public float tier_weight=0;
    }

    [Serializable]
    internal sealed class RosterProfile
    {
        public string name;
        public string[] deckIds;
    }

    [Serializable]
    internal sealed class Player
    {
        public void UseDeck(Deck d)
        {
            deckId=d.deck_id;
            deckName=d.name;
            summary=d.key_cards_summary;
            archetype=d.archetype;
            weight=d.tier_weight;
            deck=d.core_cards.ToArray();
        }
        public string name;
        public string[] deck;
        public string deckId, deckName, summary, archetype;
        public float weight;
    }

    [Serializable]
    internal sealed class Week
    {
        public int number;
        public Player[] players;
        public int[] order;
        public int[] wins;
        public bool playerEntered, feePaid;
        public bool[] playerWins;
        public bool CanEnter(bool weekendClosed,IReadOnlyList<string> deck,CardPool pool,League league) =>
            !playerEntered && !Settled && weekendClosed && new DeckCheck(deck,pool,league).Legal;
        public string[] banned;
        public string[] hot;
        public string[] cold;
        public int pick, stake, paid;
        public const int Odds = 4;
        public bool Settled => players != null && players.Length > 0 && order != null && order.Length == players.Length;

        public bool PlaceBet(int day, int choice, int amount, int cash)
        {
            if (day < 1 || (day - 1) / 7 + 1 != number || (day - 1) % 7 >= 5 ||
                stake != 0 || Settled || choice < 0 || choice >= (players?.Length ?? 0) ||
                amount < 1 || amount > cash || amount > int.MaxValue / Odds) return false;
            pick = choice;
            stake = amount;
            return true;
        }

        private static T[] Shuffle<T>(IEnumerable<T> source, Random random)
        {
            var a = source.ToArray();
            for (int i = a.Length - 1; i > 0; --i)
            {
                int j = random.Next(i + 1);
                (a[i], a[j]) = (a[j], a[i]);
            }
            return a;
        }

        public static Player PickFromProfile(RosterProfile profile, CardPool pool, Random rng)
        {
            var decks = pool.Decks.ToArray();
            string chosenId = (profile.deckIds != null && profile.deckIds.Length > 0)
                ? profile.deckIds[rng.Next(profile.deckIds.Length)]
                : null;
            var preset = chosenId != null ? decks.FirstOrDefault(d => d.deck_id == chosenId) : null;
            if (preset == null) preset = decks[rng.Next(decks.Length)];
            return new Player
            {
                name = profile.name,
                deckId = preset.deck_id,
                deckName = preset.name,
                summary = preset.key_cards_summary,
                archetype = preset.archetype,
                weight = preset.tier_weight,
                deck = preset.core_cards.ToArray()
            };
        }

        public static Week Create(int week, CardPool pool, Random rng, RosterProfile[] roster = null, Week previous = null)
        {
            if (roster == null || roster.Length < 4)
            {
                var names = L.Players();
                var presets = Shuffle(pool.Decks, rng);
                return new Week
                {
                    number = week,
                    players = Shuffle(names, rng).Take(4).Select((n, i) => new Player
                    {
                        name = n,
                        deckId = presets[i].deck_id, deckName = presets[i].name,
                        summary = presets[i].key_cards_summary, archetype = presets[i].archetype,
                        weight = presets[i].tier_weight, deck = presets[i].core_cards.ToArray()
                    }).ToArray(),
                    order = Array.Empty<int>(),
                    banned = Array.Empty<string>(),
                    hot = Array.Empty<string>(),
                    cold = Array.Empty<string>()
                };
            }

            // Fixed 8-player full round-robin roster every week
            var selected = roster.ToList();
            var lineup = selected.Select(r => PickFromProfile(r, pool, rng)).ToArray();
            var assigned = new HashSet<string>();
            foreach (var player in lineup)
            {
                if (assigned.Add(player.deckId)) continue;
                var spare = pool.Decks.FirstOrDefault(d => !assigned.Contains(d.deck_id));
                if(spare==null) continue;
                assigned.Add(spare.deck_id);
                player.UseDeck(spare);
            }
            return new Week
            {
                number = week,
                players = lineup,
                order = Array.Empty<int>(),
                wins = Array.Empty<int>(),
                banned = Array.Empty<string>(),
                hot = Array.Empty<string>(),
                cold = Array.Empty<string>()
            };
        }

        public void Finish(CardPool pool, Random rng, string[] playerDeck = null, string playerName = null)
        {
            if (Settled) return;
            if (playerDeck != null && playerDeck.Length == 20 && !playerEntered)
            {
                var summaryNames = playerDeck.Select(id => pool.Find(id)?.Name)
                    .Where(n => !string.IsNullOrEmpty(n)).Distinct().Take(3).ToArray();
                var customPlayer = new Player
                {
                    name = string.IsNullOrWhiteSpace(playerName) ? L.Ui("League.owner") : playerName,
                    deckId = "player_custom",
                    deckName = L.Ui("League.playerDeck"),
                    summary = string.Join(LocalizationManager.Get("ui", "Common.listSep", ", "), summaryNames),
                    archetype = L.Ui("League.custom"),
                    weight = 1.0f,
                    deck = playerDeck.ToArray()
                };
                players = players.Concat(new[] { customPlayer }).ToArray();
                playerEntered = true;
                playerWins = new bool[players.Length-1];
            }

            int n = players.Length;
            wins = new int[n];
            // Single round-robin: every pair plays 1 real AI match (8 players = 28 matches; 9 players = 36 matches)
            for (int i = 0; i < n; i++)
            {
                for (int j = i + 1; j < n; j++)
                {
                    var match = BattleSimulator.Simulate(players[i].deck, players[j].deck, pool, rng);
                    if (playerWins != null && j == n-1) playerWins[i] = match.WinnerIndex != 0;
                    if (match.WinnerIndex == 0) wins[i]++;
                    else wins[j]++;
                }
            }
            // Rank by wins descending; random tie-breaker guarantees unique 1st & last place
            var tieBreak = Enumerable.Range(0, n).Select(_ => rng.NextDouble()).ToArray();
            order = Enumerable.Range(0, n)
                .OrderByDescending(i => wins[i])
                .ThenBy(i => tieBreak[i])
                .ToArray();

            AssignTrends(pool, rng);
        }

        // Keep representative IDs for saves and newspaper art. Each name gets one ticket.
        internal void AssignTrends(CardPool pool, Random rng)
        {
            if (!Settled) return;
            string Name(string id) => pool.Find(id)?.Name;
            string[] Candidates(Player player)
            {
                var ids = player.deck;
                if (ids == null || ids.Length != 20)
                    ids = pool.Decks.FirstOrDefault(d => d.deck_id == player.deckId)?.core_cards ?? ids;
                return (ids ?? Array.Empty<string>()).Where(id => Name(id) != null)
                    .GroupBy(Name).Select(group => group.First()).ToArray();
            }
            var winner = Candidates(players[order[0]]);
            var last = Candidates(players[order[order.Length - 1]]);
            var lastNames = new HashSet<string>(last.Select(Name));
            var used = new HashSet<string>();
            int sharedBudget = Math.Max(0, lastNames.Count - 10);
            var podium = new List<string>(12);
            // Existing entries first so patching an old week only replaces conflicts.
            var prior = (banned ?? Array.Empty<string>()).Concat(hot ?? Array.Empty<string>());
            foreach (var id in prior.Concat(Shuffle(winner, rng)))
            {
                string name = Name(id);
                if (name == null || used.Contains(name) || !winner.Contains(id)) continue;
                if (lastNames.Contains(name))
                {
                    if (sharedBudget <= 0) continue;
                    sharedBudget--;
                }
                used.Add(name);
                podium.Add(id);
                if (podium.Count == 12) break;
            }
            if (podium.Count < 12)
            {
                foreach (var c in Shuffle(pool.Cards, rng))
                {
                    if (used.Contains(c.Name) || lastNames.Contains(c.Name)) continue;
                    used.Add(c.Name);
                    podium.Add(c.Id);
                    if (podium.Count == 12) break;
                }
            }
            banned = podium.Take(2).ToArray();
            hot = podium.Skip(2).Take(10).ToArray();
            var coldList = (cold ?? Array.Empty<string>()).Concat(Shuffle(last, rng))
                .Where(id => last.Contains(id) && used.Add(Name(id))).Take(10).ToList();
            if (coldList.Count < 10)
            {
                foreach (var c in Shuffle(pool.Cards, rng))
                {
                    if (!used.Add(c.Name)) continue;
                    coldList.Add(c.Id);
                    if (coldList.Count == 10) break;
                }
            }
            cold = coldList.ToArray();
        }

        [NonSerialized] private Dictionary<string, Status> trends;
        [NonSerialized] private string[] indexedBan, indexedHot, indexedCold;
        [NonSerialized] private CardPool indexedPool;

        public Status Classify(Card card, CardPool pool)
        {
            if (card == null || !Settled) return Status.Normal;
            if (indexedPool != pool || indexedBan != banned || indexedHot != hot || indexedCold != cold)
            {
                trends = new Dictionary<string, Status>(StringComparer.Ordinal);
                void Index(string[] ids, Status status)
                {
                    foreach (var id in ids ?? Array.Empty<string>())
                        if (pool.Find(id) is Card c) trends[c.Name] = status;
                }
                Index(cold ?? players?[order[order.Length - 1]]?.deck, Status.Cold);
                Index(hot ?? players?[order[0]]?.deck, Status.Hot);
                Index(banned, Status.Banned);
                indexedBan = banned;
                indexedHot = hot;
                indexedCold = cold;
                indexedPool = pool;
            }
            return trends.TryGetValue(card.Name, out var status) ? status : Status.Normal;
        }
    }

    [Serializable]
    internal sealed class DeckCheck
    {
        internal readonly Card[] Duplicates, Bans;
        internal readonly bool Legal;
        internal DeckCheck(IReadOnlyList<string> ids,CardPool pool,League league)
        {
            var cards=(ids??Array.Empty<string>()).Select(pool.Find).Where(c=>c!=null).ToArray();
            var groups=cards.GroupBy(c=>c.Name,StringComparer.Ordinal).ToArray();
            Duplicates=groups.Where(g=>g.Count()>2).SelectMany(g=>g).ToArray();
            Bans=groups.Select(g=>g.First()).Where(c=>league.StatusOf(c,pool)==Status.Banned).ToArray();
            Legal=ids?.Count==20 && cards.Length==20 && Duplicates.Length==0 && Bans.Length==0;
        }
    }

    internal sealed class TournamentAward
    {
        public int week,rank,delivered;
        public bool credited;
        // v0.6.45 stored only the rank. Freeze cash, item, and count at settlement so historical awards stay intact.
        public int? cashAtSettlement;
        public string itemAtSettlement;
        public int? countAtSettlement;
        public int sessionSeed;
        internal static TournamentAward Create(int week,int rank,int sessionSeed=0) =>
            new TournamentAward
            {
                week=week,
                rank=rank,
                cashAtSettlement=CashFor(rank),
                itemAtSettlement=ItemFor(rank),
                countAtSettlement=CountFor(rank),
                sessionSeed=sessionSeed
            };
        internal static TournamentAward CreateCompletedDisplay(int week,int rank)
        {
            var a=Create(week,rank);
            a.credited=true;
            a.delivered=a.Count;
            return a;
        }
        internal int Cash=>cashAtSettlement ?? LegacyCashFor(rank);
        private static int CashFor(int rank)=>rank switch {1=>3000,2=>2000,3=>1000,4=>900,5=>600,6=>600,7=>400,8=>400,9=>300,_=>0};
        private static int LegacyCashFor(int rank)=>rank switch {1=>2000,2=>2000,3=>2000,4=>1000,5=>500,6=>500,7=>300,8=>300,9=>100,_=>0};
        internal string Item=>string.IsNullOrEmpty(itemAtSettlement) ? LegacyItemFor(rank) : itemAtSettlement;
        private static string ItemFor(int rank)=>rank>=1 && rank<=3 ? Market.FoilToken : Market.Pack;
        private static string LegacyItemFor(int rank)=>rank==1 ? Market.FoilToken : Market.Pack;
        internal int Count=>countAtSettlement ?? LegacyCountFor(rank);
        private static int CountFor(int rank)=>rank switch {1=>3,2=>2,3=>1,4=>9,5=>6,6=>6,7=>4,8=>4,9=>3,_=>0};
        private static int LegacyCountFor(int rank)=>rank==2?5:1;
        internal bool Complete=>credited && delivered==Count;
        internal void Deliver(int balance,Action<int> credit,Func<string,bool> give,Action save)
        {
            if(Cash==0) return;
            if(!credited && balance<=int.MaxValue-Cash)
            {
                credit(Cash);
                credited=true;
                save();
            }
            while(delivered<Count && give(Item))
            {
                delivered++;
                save();
            }
        }
    }

    internal sealed class PrizeNotice
    {
        public int week=0,rank=0;
        public bool delivered,claimed;
        public int Reward=>rank switch {1=>5000,2=>3000,3=>1000,4=>500,5=>500,6=>500,7=>200,8=>100,9=>100,_=>0};
        public bool Claim(int cash,Action<int> credit)
        {
            if(claimed || Reward==0 || cash>int.MaxValue-Reward) return false;
            claimed=true;
            try { credit(Reward); }
            catch { claimed=false; throw; }
            return true;
        }
    }

    [Serializable]
    internal sealed class MatchLog
    {
        public int index;
        public string opponentName;
        public string opponentDeckId;
        public bool won;
        public int scoreA;
        public int scoreB;
        public int turns;
    }

    [Serializable]
    internal sealed class ArenaSession
    {
        public int weekNumber;
        public bool active;
        public bool settled;
        public int currentIndex;
        public bool awaitingNext;
        public int seed;
        public string[] opponentIds=Array.Empty<string>();
        public Player[] opponents=Array.Empty<Player>();
        public List<MatchLog> playerMatches=new List<MatchLog>();
        public int[] npcWins=Array.Empty<int>();
        public int[] npcLosses=Array.Empty<int>();
        public int finalRank;
        public int playerWins;
        public int playerLosses;
        public string lastDeckName;

        internal Player CurrentOpponent =>
            opponents!=null && currentIndex>=0 && currentIndex<opponents.Length ? opponents[currentIndex] : null;
    }

    [Serializable]
    internal sealed class League
    {
        public int seed;
        public RosterProfile[] roster;
        public Week current;
        public ArenaSession session;
        public List<TournamentAward> awards=new List<TournamentAward>();
        // Legacy field kept only so pre-formalization unclaimed payouts still drain cleanly.
        public List<TournamentAward> testPayouts=new List<TournamentAward>();
        internal IEnumerable<TournamentAward> PendingAwards() =>
            awards.Concat(testPayouts ?? Enumerable.Empty<TournamentAward>()).Where(a=>!a.Complete);

        private static Player ClonePlayer(Player src) => new Player
        {
            name=src.name,
            deckId=src.deckId,
            deckName=src.deckName,
            summary=src.summary,
            archetype=src.archetype,
            weight=src.weight,
            deck=src.deck!=null ? src.deck.ToArray() : Array.Empty<string>()
        };

        internal ArenaSession EnsureArenaSession(CardPool pool)
        {
            if(pool==null || current==null || current.players==null || current.players.Length<8) return null;

            // Reuse existing session for same week (never re-roll opponents or matches).
            if(session!=null && session.weekNumber==current.number &&
               session.opponents!=null && session.opponents.Length==8 &&
               (session.active || (session.settled && current.playerEntered)))
            {
                if(session.playerMatches==null) session.playerMatches=new List<MatchLog>();
                if(session.npcWins==null || session.npcWins.Length!=8) session.npcWins=new int[8];
                if(session.npcLosses==null || session.npcLosses.Length!=8) session.npcLosses=new int[8];
                return session;
            }

            // If official week was already settled (e.g. legacy save before Stage-06), reflect settled view.
            if(current.playerEntered && current.Settled)
            {
                var opps=current.players.Take(8).Select(ClonePlayer).ToArray();
                var logs=new List<MatchLog>(8);
                int pw=0,pl=0;
                for(int i=0;i<8;i++)
                {
                    bool w=current.playerWins!=null && i<current.playerWins.Length && current.playerWins[i];
                    if(w) pw++; else pl++;
                    logs.Add(new MatchLog{index=i,opponentName=opps[i].name,opponentDeckId=opps[i].deckId,won=w});
                }
                int pIdx=Array.FindIndex(current.players,p=>p.deckId=="player_custom");
                int rank=pIdx>=0 && current.order!=null ? 1+Array.IndexOf(current.order,pIdx) : 9;
                session=new ArenaSession
                {
                    weekNumber=current.number,active=false,settled=true,
                    currentIndex=7,awaitingNext=false,seed=unchecked(seed ^ (current.number*486187739) ^ 104729),
                    opponents=opps,opponentIds=opps.Select(p=>p.deckId).ToArray(),
                    playerMatches=logs,npcWins=new int[8],npcLosses=new int[8],
                    finalRank=rank,playerWins=pw,playerLosses=pl,lastDeckName=L.Ui("League.playerDeck")
                };
                return session;
            }

            var lineup=current.players.Take(8).Select(ClonePlayer).ToArray();
            int sSeed=unchecked(seed ^ (current.number*486187739) ^ 104729);
            var npcWins=new int[8];
            var npcLosses=new int[8];
            var npcRng=new Random(sSeed);
            for(int i=0;i<8;i++)
            {
                for(int j=i+1;j<8;j++)
                {
                    var m=BattleSimulator.Simulate(lineup[i].deck,lineup[j].deck,pool,npcRng);
                    if(m.WinnerIndex==0) { npcWins[i]++; npcLosses[j]++; }
                    else { npcWins[j]++; npcLosses[i]++; }
                }
            }

            session=new ArenaSession
            {
                weekNumber=current.number,
                active=true,
                settled=false,
                currentIndex=0,
                awaitingNext=false,
                seed=sSeed,
                opponents=lineup,
                opponentIds=lineup.Select(p=>p.deckId).ToArray(),
                playerMatches=new List<MatchLog>(8),
                npcWins=npcWins,
                npcLosses=npcLosses,
                finalRank=0,
                playerWins=0,
                playerLosses=0,
                lastDeckName=L.Ui("League.playerDeck")
            };
            return session;
        }

        private MatchLog SimulateSessionMatch(string[] playerDeckSnapshot,int oppIndex,CardPool pool)
        {
            var opp=session.opponents[oppIndex];
            int matchSeed=unchecked(session.seed ^ ((oppIndex+1)*16777619) ^ 0x517cc1b7);
            var res=BattleSimulator.Simulate(playerDeckSnapshot,opp.deck,pool,new Random(matchSeed));
            return new MatchLog
            {
                index=oppIndex,
                opponentName=opp.name,
                opponentDeckId=opp.deckId,
                won=res.WinnerIndex==0,
                scoreA=res.ScoreA,
                scoreB=res.ScoreB,
                turns=res.Turns
            };
        }

        internal MatchLog PlayNextMatch(string[] livePlayerDeck,CardPool pool,string deckName=null)
        {
            if(session==null || !session.active || session.settled || session.awaitingNext ||
               session.currentIndex<0 || session.currentIndex>=8 || pool==null) return null;
            if(!new DeckCheck(livePlayerDeck,pool,this).Legal) return null;
            var snapshot=livePlayerDeck.ToArray();
            var logEntry=SimulateSessionMatch(snapshot,session.currentIndex,pool);
            session.playerMatches.Add(logEntry);
            if(logEntry.won) session.playerWins++; else session.playerLosses++;
            if(!string.IsNullOrWhiteSpace(deckName)) session.lastDeckName=deckName;
            if(session.playerMatches.Count<8)
                session.awaitingNext=true;
            else
                FinalizeArenaSession(pool,snapshot);
            return logEntry;
        }

        internal bool AdvanceNextOpponent()
        {
            if(session==null || !session.active || session.settled || !session.awaitingNext) return false;
            if(session.currentIndex+1>=8) return false;
            session.awaitingNext=false;
            session.currentIndex++;
            return true;
        }

        internal bool QuickFinishRemaining(string[] livePlayerDeck,CardPool pool,string deckName=null)
        {
            if(session==null || !session.active || session.settled || session.awaitingNext || pool==null) return false;
            if(!new DeckCheck(livePlayerDeck,pool,this).Legal) return false;
            var snapshot=livePlayerDeck.ToArray();
            if(!string.IsNullOrWhiteSpace(deckName)) session.lastDeckName=deckName;
            for(int i=session.currentIndex;i<8;i++)
            {
                if(session.playerMatches.Any(m=>m.index==i)) continue;
                var logEntry=SimulateSessionMatch(snapshot,i,pool);
                session.playerMatches.Add(logEntry);
                if(logEntry.won) session.playerWins++; else session.playerLosses++;
            }
            session.currentIndex=7;
            session.awaitingNext=false;
            FinalizeArenaSession(pool,snapshot);
            return true;
        }

        private void FinalizeArenaSession(CardPool pool,string[] lastPlayerDeck)
        {
            if(session==null || session.settled) return;
            var totalWins=new int[9];
            for(int i=0;i<8;i++)
            {
                int w=session.npcWins!=null && i<session.npcWins.Length ? session.npcWins[i] : 0;
                var m=session.playerMatches.FirstOrDefault(x=>x.index==i);
                if(m!=null && !m.won) w++;
                totalWins[i]=w;
            }
            totalWins[8]=session.playerWins;

            var rng=new Random(unchecked(session.seed ^ 99173));
            var tieBreak=Enumerable.Range(0,9).Select(_=>rng.NextDouble()).ToArray();
            var order=Enumerable.Range(0,9)
                .OrderByDescending(i=>totalWins[i])
                .ThenBy(i=>tieBreak[i])
                .ToArray();
            int rank=1+Array.IndexOf(order,8);
            session.finalRank=rank;
            session.settled=true;
            session.active=false;
            session.awaitingNext=false;

            var award=TournamentAward.Create(session.weekNumber,rank,session.seed);
            if(current!=null && current.number==session.weekNumber && !current.playerEntered && !current.Settled)
            {
                var deckCopy=lastPlayerDeck!=null && lastPlayerDeck.Length==20 ? lastPlayerDeck.ToArray() : Array.Empty<string>();
                var summaryNames=deckCopy.Select(id=>pool.Find(id)?.Name)
                    .Where(n=>!string.IsNullOrEmpty(n)).Distinct().Take(3).ToArray();
                var customPlayer=new Player
                {
                    name=L.Ui("League.owner"),
                    deckId="player_custom",
                    deckName=string.IsNullOrWhiteSpace(session.lastDeckName)?L.Ui("League.playerDeck"):session.lastDeckName,
                    summary=string.Join(LocalizationManager.Get("ui","Common.listSep",", "),summaryNames),
                    archetype=L.Ui("League.custom"),
                    weight=1.0f,
                    deck=deckCopy
                };
                current.players=session.opponents.Select(ClonePlayer).Concat(new[]{customPlayer}).ToArray();
                current.playerEntered=true;
                current.playerWins=Enumerable.Range(0,8)
                    .Select(i=>session.playerMatches.FirstOrDefault(m=>m.index==i)?.won ?? false)
                    .ToArray();
                current.wins=totalWins;
                current.order=order;
                current.AssignTrends(pool,Stream(current.number,104729));
                if(current.stake>0 && current.order[0]==current.pick)
                {
                    current.paid=checked(current.stake*Week.Odds);
                    outstanding=checked(outstanding+current.paid);
                }
                result=current;
                awards.Add(award);
            }
        }

        internal TournamentAward GetSessionAward()
        {
            if(session==null || !session.settled) return null;
            return awards.LastOrDefault(a=>a.week==session.weekNumber)
                ?? TournamentAward.CreateCompletedDisplay(session.weekNumber,session.finalRank);
        }

        public int refundDue;
        public int boxesDue;
        internal void ConvertPrepayment(int today)
        {
            if(current?.feePaid!=true || current.Settled || current.playerEntered ||
               current.number!=1+(today-1)/7 || result?.number==current.number) return;
            refundDue=500;
            current.feePaid=false;
        }

        public Week result;
        public int offset, outstanding;
        public List<PrizeNotice> notices=new List<PrizeNotice>();
        public Agenda agenda;

        private static string[] FixedNames => L.Players();

        // Reconstruct the same Sunday draw if the previous save missed the night hook.
        private Random Stream(int week, int phase) =>
            new Random(unchecked(seed ^ (week * 486187739) ^ phase));

        public void EnsureRoster(CardPool pool)
        {
            var decks = pool?.Decks?.ToArray();
            if (decks == null || decks.Length == 0) return;
            if (roster != null && roster.Length == FixedNames.Length && roster.All(r => r != null && r.deckIds != null && r.deckIds.Length > 0))
                return;
            var rng = Stream(0, 77713);
            var shuffledDecks = decks.ToArray();
            for (int i = shuffledDecks.Length - 1; i > 0; --i)
            {
                int j = rng.Next(i + 1);
                (shuffledDecks[i], shuffledDecks[j]) = (shuffledDecks[j], shuffledDecks[i]);
            }
            var buckets = Enumerable.Range(0, FixedNames.Length).Select(_ => new List<string>()).ToArray();
            for (int i = 0; i < shuffledDecks.Length; i++)
                buckets[i % FixedNames.Length].Add(shuffledDecks[i].deck_id);
            roster = FixedNames.Select((name, idx) => new RosterProfile
            {
                name = name,
                deckIds = buckets[idx].Count > 0 ? buckets[idx].ToArray() : new[] { shuffledDecks[idx % shuffledDecks.Length].deck_id }
            }).ToArray();
        }

        private void RepairTrends(Week week, CardPool pool)
        {
            if (week == null || !week.Settled) return;
            if (week.banned?.Length == 2 && week.hot?.Length == 10 && week.cold?.Length == 10 &&
                week.banned.Concat(week.hot).Concat(week.cold).Select(id => pool.Find(id)?.Name)
                    .Where(n => n != null).Distinct().Count() == 22) return;
            week.AssignTrends(pool, Stream(week.number, 104729));
        }

        public void Sync(int day, bool bedtime, CardPool pool)
        {
            if (day < 1) return;
            EnsureRoster(pool);
            RepairTrends(result, pool);
            if (current != result) RepairTrends(current, pool);
            if (agenda == null || agenda.day != day) agenda = Agenda.Plan(day, seed, pool);
            int number = 1 + (day - 1) / 7;
            if (current == null || current.number != number)
            {
                if (current != null && current.number == number - 1 && result?.number != number - 1)
                    Settle(pool);
                if (result?.number != number - 1) result = null;
                current = Week.Create(number, pool, Stream(number, 0), roster, result);
            }
            // Upgrade an open legacy 4-player or incomplete week to the fixed 8-player round-robin lineup.
            if (!current.Settled &&
                (current.players == null || current.players.Length < FixedNames.Length ||
                 current.players.Any(p => string.IsNullOrEmpty(p.deckId) || p.deck?.Length != 20)))
            {
                var prior=current;
                current = Week.Create(number, pool, Stream(number, 0), roster, result);
                current.feePaid=prior.feePaid;
                current.pick=prior.pick;
                current.stake=prior.stake;
            }
            if (bedtime && day % 7 == 0 && result?.number != number) Settle(pool);
        }

        private void Settle(CardPool pool)
        {
            current.Finish(pool, Stream(current.number, 104729));
            if (current.stake > 0 && current.order[0] == current.pick)
            {
                current.paid = checked(current.stake * Week.Odds);
                outstanding = checked(outstanding + current.paid);
            }
            result = current;
        }

        public bool SettleWithPlayer(CardPool pool, string[] playerDeck, bool weekendClosed, out int playerRank, string playerName = null)
        {
            playerRank = 0;
            if(current==null || pool==null || current.players?.Length!=8 ||
               !current.CanEnter(weekendClosed,playerDeck,pool,this)) return false;
            current.Finish(pool, Stream(current.number, 104729), playerDeck, playerName);
            if (current.stake > 0 && current.order[0] == current.pick)
            {
                current.paid = checked(current.stake * Week.Odds);
                outstanding = checked(outstanding + current.paid);
            }
            result = current;
            int pIdx = Array.FindIndex(current.players, p => p.deckId == "player_custom");
            playerRank = pIdx >= 0 ? 1 + Array.IndexOf(current.order, pIdx) : current.players.Length;
            awards.Add(TournamentAward.Create(current.number,playerRank));
            return true;
        }

        public void NextMonday(int vanillaDay, CardPool pool)
        {
            int today = vanillaDay + offset;
            offset += 7 - (today - 1) % 7;
            Sync(vanillaDay + offset, false, pool);
        }

        public Status StatusOf(Card card,CardPool pool) => result?.Classify(card,pool) ?? Status.Normal;
    }
}
