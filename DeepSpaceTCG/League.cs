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
        public const int EntryFee=500;
        public bool TryPay(int cash,Action<int> debit)
        {
            if(Settled || feePaid || cash<EntryFee) return false;
            feePaid=true;
            try { debit(EntryFee); }
            catch { feePaid=false; throw; }
            return true;
        }

        internal static bool DuplicateNames(IEnumerable<string> deck,CardPool pool) =>
            deck.GroupBy(id=>pool.Find(id)?.Name,StringComparer.Ordinal).Any(g=>g.Count()>2);
        public bool CanEnter(bool weekendClosed,IReadOnlyList<string> deck,CardPool pool) =>
            feePaid && !Settled && weekendClosed && deck?.Count==20 &&
            deck.All(id=>pool.Find(id)!=null) && !DuplicateNames(deck,pool);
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
                var names = new[] { "洛星", "南柯", "伊芙", "白隼", "赤砂", "灯塔", "小满", "墨羽" };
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

        public void Finish(CardPool pool, Random rng, string[] playerDeck = null, string playerName = "开店的")
        {
            if (Settled) return;
            if (playerDeck != null && playerDeck.Length == 20 && !playerEntered)
            {
                var summaryNames = playerDeck.Select(id => pool.Find(id)?.Name)
                    .Where(n => !string.IsNullOrEmpty(n)).Distinct().Take(3).ToArray();
                var customPlayer = new Player
                {
                    name = string.IsNullOrWhiteSpace(playerName) ? "开店的" : playerName,
                    deckId = "player_custom",
                    deckName = "自组参赛卡组",
                    summary = string.Join("、", summaryNames),
                    archetype = "店主自组",
                    weight = 1.0f,
                    deck = playerDeck.ToArray()
                };
                players = players.Concat(new[] { customPlayer }).ToArray();
                playerEntered = true;
            }

            int n = players.Length;
            wins = new int[n];
            // Single round-robin: every pair plays 1 real AI match (8 players = 28 matches; 9 players = 36 matches)
            for (int i = 0; i < n; i++)
            {
                for (int j = i + 1; j < n; j++)
                {
                    var match = BattleSimulator.Simulate(players[i].deck, players[j].deck, pool, rng);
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
    internal sealed class PrizeNotice
    {
        public int week,rank;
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
    internal sealed class League
    {
        public int seed;
        public RosterProfile[] roster;
        public Week current;
        public Week result;
        public int offset, outstanding;
        public List<PrizeNotice> notices=new List<PrizeNotice>();
        public Agenda agenda;

        private static readonly string[] FixedNames = { "洛星", "南柯", "伊芙", "白隼", "赤砂", "灯塔", "小满", "墨羽" };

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

        public bool SettleWithPlayer(CardPool pool, string[] playerDeck, bool weekendClosed, out int playerRank, string playerName = "开店的")
        {
            playerRank = 0;
            if(current==null || pool==null || current.players?.Length!=8 ||
               !current.CanEnter(weekendClosed,playerDeck,pool)) return false;
            current.Finish(pool, Stream(current.number, 104729), playerDeck, playerName);
            if (current.stake > 0 && current.order[0] == current.pick)
            {
                current.paid = checked(current.stake * Week.Odds);
                outstanding = checked(outstanding + current.paid);
            }
            result = current;
            int pIdx = Array.FindIndex(current.players, p => p.deckId == "player_custom");
            playerRank = pIdx >= 0 ? 1 + Array.IndexOf(current.order, pIdx) : current.players.Length;
            notices.Add(new PrizeNotice{week=current.number,rank=playerRank});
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
