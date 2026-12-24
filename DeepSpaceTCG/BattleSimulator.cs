using System;
using System.Collections.Generic;
using System.Linq;

namespace DeepSpaceTCG
{
    internal readonly struct BattleCardSpec
    {
        public readonly string Id;
        public readonly string Name;
        public readonly string Type;
        public readonly int MaxHp;
        public readonly int Atk;
        public readonly int Cost;
        public readonly bool IsAce;
        public readonly string Category;
        public readonly string Stage;
        public readonly string EvolvesFrom;
        public readonly string Weakness;
        public readonly int RetreatCost;
        public readonly bool IsPokemon;

        public BattleCardSpec(string id, string name, string type, int maxHp, int atk, int cost, bool isAce)
            : this(id, name, type, maxHp, atk, cost, isAce, "pokemon", "basic", "", "", 1, true)
        {
        }

        public BattleCardSpec(string id, string name, string type, int maxHp, int atk, int cost, bool isAce,
            string category, string stage, string evolvesFrom, string weakness, int retreatCost, bool isPokemon)
        {
            Id = id; Name = name; Type = type;
            MaxHp = maxHp; Atk = atk; Cost = cost;
            IsAce = isAce;
            Category = category ?? "pokemon";
            Stage = stage ?? "";
            EvolvesFrom = evolvesFrom ?? "";
            Weakness = weakness ?? "";
            RetreatCost = retreatCost > 0 ? retreatCost : 1;
            IsPokemon = isPokemon;
        }
    }

    internal sealed class BattleMatchResult
    {
        public int WinnerIndex; // 0 = deckA, 1 = deckB
        public int ScoreA;
        public int ScoreB;
        public int Turns;
    }

    /// <summary>
    /// Pocket 快速规则回合状态机。卡牌效果一律交给 EffectVM 解释执行。
    /// </summary>
    internal static class BattleSimulator
    {
        private const int MaxBench = 3;
        private const int WinPoints = 3;
        private const int MaxTurns = 40;
        private const int WeaknessBonus = 20;

        private sealed class Unit
        {
            public BattleCardSpec Spec;
            public int Hp;
            public int Energy;
            public int TurnPlayed;
            public string Status;
            public bool Alive => Hp > 0;
        }

        private sealed class Side
        {
            public List<BattleCardSpec> Deck;
            public List<BattleCardSpec> Hand = new List<BattleCardSpec>(8);
            public Unit Active;
            public List<Unit> Bench = new List<Unit>(MaxBench);
            public int Points;
            public int TurnBoost;
            public bool EnergyPlayed;
            public bool SupporterPlayed;
            public int SupportersThisTurn;
            public int TotalHp => (Active != null && Active.Alive ? Active.Hp : 0) + Bench.Where(b => b.Alive).Sum(b => b.Hp);
        }

        private sealed class EffectBoard : IEffectBoard
        {
            public Side Me;
            public Side Foe;
            public Random Rng { get; set; }
            public int AttackDamage { get; set; }
            public bool LastHeads { get; set; }

            public void Draw(int count)
            {
                for (int i = 0; i < count; i++) DrawOne(Me);
            }

            public void Heal(int amount, string target)
            {
                if (amount <= 0) return;
                if (target == "self_active" && Me.Active != null && Me.Active.Alive)
                {
                    Me.Active.Hp = Math.Min(Me.Active.Spec.MaxHp, Me.Active.Hp + amount);
                    return;
                }
                HealSide(Me, amount);
            }

            public void Search(string category, string stage)
            {
                int idx = Me.Deck.FindIndex(s => MatchesSearch(s, category, stage));
                if (idx < 0) return;
                Me.Hand.Add(Me.Deck[idx]);
                Me.Deck.RemoveAt(idx);
                Shuffle(Me.Deck, Rng);
            }

            public void SwitchSelf() => BattleSimulator.SwitchSelf(Me, Foe);

            public void GustSwitch() => Gust(Foe, Me);

            public void AddEnergy(int count, string target)
            {
                for (int i = 0; i < count; i++)
                {
                    var unit = PickEnergyTarget(Me, Foe, target);
                    if (unit != null) unit.Energy++;
                }
            }

            public void DiscardEnergy(int count, string target)
            {
                var unit = target == "self_active" ? Me.Active : Foe.Active;
                if (unit == null) return;
                unit.Energy = Math.Max(0, unit.Energy - Math.Max(1, count));
            }

            public void Damage(int amount, string target)
            {
                if (amount <= 0) return;
                if (target == "foe_bench")
                {
                    var bench = Foe.Bench.FirstOrDefault(b => b.Alive);
                    if (bench == null) return;
                    bench.Hp -= amount;
                    if (!bench.Alive)
                    {
                        Me.Points += bench.Spec.IsAce ? 2 : 1;
                        Foe.Bench.Remove(bench);
                    }
                    return;
                }
                var def = target == "self_active" ? Me.Active : Foe.Active;
                if (def == null || !def.Alive) return;
                def.Hp -= amount;
            }

            public void ApplyStatus(string status, string target)
            {
                var unit = target == "self_active" ? Me.Active : Foe.Active;
                if (unit == null || !unit.Alive) return;
                unit.Status = status ?? "poison";
            }

            public bool EvalCond(string cond)
            {
                switch (cond)
                {
                    case "foe_bench": return Foe.Bench.Any(b => b.Alive);
                    case "self_bench": return Me.Bench.Any(b => b.Alive);
                    case "self_damaged": return Me.Active != null && Me.Active.Alive && Me.Active.Hp < Me.Active.Spec.MaxHp;
                    case "last_heads": return LastHeads;
                    default: return false;
                }
            }
        }

        internal static BattleCardSpec BuildSpec(Card card)
        {
            if (card == null)
                return new BattleCardSpec("fallback", "训练卡", "无", 80, 30, 1, false);

            int rank = CardPool.Rank(card);
            bool isEx = !string.IsNullOrEmpty(card.Name) &&
                        card.Name.IndexOf("ex", StringComparison.OrdinalIgnoreCase) >= 0;
            bool isAce = isEx || rank >= 3;
            uint h = StableHash(card.Id ?? card.Name ?? "");
            int hp, atk, cost;
            switch (rank)
            {
                case 0: hp = 70 + (int)(h % 2) * 10; atk = 30; cost = 1; break;
                case 1: hp = 80 + (int)(h % 2) * 10; atk = 40; cost = 1; break;
                case 2: hp = 100 + (int)(h % 2) * 10; atk = 50; cost = 2; break;
                case 3: hp = 130 + (int)(h % 3) * 10; atk = 60 + (int)((h >> 3) % 2) * 10; cost = 2; break;
                case 4: hp = 130 + (int)(h % 3) * 10; atk = 70; cost = 2; break;
                case 5: hp = 140 + (int)(h % 3) * 10; atk = 80; cost = 2 + (int)((h >> 4) % 2); break;
                default: hp = 150 + (int)(h % 3) * 10; atk = 80 + (int)((h >> 5) % 2) * 10; cost = 2 + (int)((h >> 6) % 2); break;
            }
            if (isEx && hp < 130) hp += 30;
            if (isEx && atk < 60) atk += 20;
            string type = string.IsNullOrEmpty(card.Type) ? "无" : card.Type;
            return new BattleCardSpec(card.Id, card.Name, type, hp, atk, cost, isAce);
        }

        internal static BattleCardSpec Resolve(Card card)
        {
            if (card == null)
                return new BattleCardSpec("fallback", "训练卡", "无", 80, 30, 1, false);

            var row = BattleCatalog.Find(card.Id);
            string type = string.IsNullOrEmpty(card.Type) ? "无" : card.Type;
            if (row != null)
            {
                if (row.IsPokemon)
                {
                    int rank = CardPool.Rank(card);
                    bool isEx = !string.IsNullOrEmpty(card.Name) &&
                                card.Name.IndexOf("ex", StringComparison.OrdinalIgnoreCase) >= 0;
                    bool isAce = isEx || rank >= 3;
                    int hp = row.Hp > 0 ? row.Hp : 70;
                    int atk = row.AtkDmg > 0 ? row.AtkDmg : 20;
                    int cost = row.AtkCost > 0 ? row.AtkCost : 1;
                    return new BattleCardSpec(card.Id, card.Name, type, hp, atk, cost, isAce,
                        "pokemon", string.IsNullOrEmpty(row.Stage) ? "basic" : row.Stage, row.EvolvesFrom,
                        row.Weakness, row.RetreatCost, true);
                }
                return new BattleCardSpec(card.Id, card.Name, type, 0, 0, 0, false,
                    row.Category, "", "", "", 1, false);
            }

            if (type == "其")
                return new BattleCardSpec(card.Id, card.Name, type, 0, 0, 0, false,
                    "item", "", "", "", 1, false);

            var fallback = BuildSpec(card);
            return new BattleCardSpec(fallback.Id, fallback.Name, fallback.Type, fallback.MaxHp, fallback.Atk,
                fallback.Cost, fallback.IsAce, "pokemon", "basic", "", "", 1, true);
        }

        private static uint StableHash(string s)
        {
            uint h = 2166136261u;
            for (int i = 0; i < s.Length; i++) h = (h ^ s[i]) * 16777619u;
            return h;
        }

        internal static bool HasAdvantage(string atkType, string defType)
        {
            if (string.IsNullOrEmpty(atkType) || string.IsNullOrEmpty(defType)) return false;
            return (atkType == "火" && (defType == "草" || defType == "钢"))
                || (atkType == "水" && defType == "火")
                || (atkType == "草" && (defType == "水" || defType == "恶"))
                || (atkType == "雷" && defType == "水")
                || (atkType == "斗" && (defType == "雷" || defType == "恶" || defType == "无"))
                || (atkType == "超" && defType == "斗")
                || (atkType == "恶" && defType == "超")
                || (atkType == "钢" && (defType == "超" || defType == "龙"))
                || (atkType == "龙" && defType == "龙");
        }

        private static bool WeaknessHit(Unit atk, Unit def)
        {
            if (atk == null || def == null || !atk.Alive || !def.Alive) return false;
            if (!string.IsNullOrEmpty(def.Spec.Weakness)) return atk.Spec.Type == def.Spec.Weakness;
            return HasAdvantage(atk.Spec.Type, def.Spec.Type);
        }

        internal static BattleMatchResult Simulate(IReadOnlyList<string> deckA, IReadOnlyList<string> deckB, CardPool pool, Random rng)
        {
            BattleDebug.Reset();
            EffectVM.ResetStats();
            EffectCatalog.EnsureDefaults();
            var sideA = InitSide(deckA, pool, rng);
            var sideB = InitSide(deckB, pool, rng);
            int turn = 0;
            int first = rng.Next(2);

            while (turn < MaxTurns && sideA.Points < WinPoints && sideB.Points < WinPoints)
            {
                bool aTurn = ((turn + first) & 1) == 0;
                var me = aTurn ? sideA : sideB;
                var foe = aTurn ? sideB : sideA;
                turn++;

                if (me.Active == null || !me.Active.Alive)
                {
                    if (!PromoteBest(me, foe, turn)) break;
                }
                if (foe.Active == null || !foe.Active.Alive)
                {
                    if (!PromoteBest(foe, me, turn)) break;
                }

                TickStatus(me);
                TickStatus(foe);
                if (foe.Active != null && !foe.Active.Alive)
                {
                    me.Points += foe.Active.Spec.IsAce ? 2 : 1;
                    foe.Active = null;
                    if (me.Points >= WinPoints) break;
                    if (!PromoteBest(foe, me, turn))
                    {
                        me.Points = WinPoints;
                        break;
                    }
                }

                me.TurnBoost = 0;
                me.EnergyPlayed = false;
                me.SupporterPlayed = false;
                me.SupportersThisTurn = 0;

                DrawOne(me);
                PlayTrainers(me, foe, rng);
                FillBench(me, turn);
                TryEvolve(me, turn);
                AttachEnergy(me, foe);
                TryRetreat(me, foe);

                bool skipAttack = IsAttackBlocked(me.Active);
                if (turn == 1)
                {
                    BattleDebug.FirstTurnAttacksBlocked++;
                    skipAttack = true;
                }
                if (!skipAttack && me.Active != null && me.Active.Alive && me.Active.Energy >= me.Active.Spec.Cost &&
                    foe.Active != null && foe.Active.Alive)
                    ExecuteAttack(me, foe, rng);

                if (me.Active != null && me.Active.Status == "paralyze") me.Active.Status = null;

                if (BattleDebug.MaxSupportersInTurn < me.SupportersThisTurn)
                    BattleDebug.MaxSupportersInTurn = me.SupportersThisTurn;

                if (foe.Active != null && !foe.Active.Alive)
                {
                    me.Points += foe.Active.Spec.IsAce ? 2 : 1;
                    foe.Active = null;
                    if (me.Points >= WinPoints) break;
                    if (!PromoteBest(foe, me, turn))
                    {
                        me.Points = WinPoints;
                        break;
                    }
                }
            }

            int winner;
            if (sideA.Points != sideB.Points) winner = sideA.Points > sideB.Points ? 0 : 1;
            else if (sideA.TotalHp != sideB.TotalHp) winner = sideA.TotalHp > sideB.TotalHp ? 0 : 1;
            else winner = rng.Next(2);

            return new BattleMatchResult
            {
                WinnerIndex = winner,
                ScoreA = sideA.Points,
                ScoreB = sideB.Points,
                Turns = turn
            };
        }

        private static void TickStatus(Side side)
        {
            void Hit(Unit unit)
            {
                if (unit == null || !unit.Alive) return;
                if (unit.Status == "poison") unit.Hp -= 10;
                else if (unit.Status == "burn") unit.Hp -= 20;
            }
            Hit(side.Active);
            foreach (var bench in side.Bench) Hit(bench);
            side.Bench.RemoveAll(b => !b.Alive);
        }

        private static bool IsAttackBlocked(Unit unit)
        {
            if (unit == null) return true;
            if (unit.Status == "sleep" || unit.Status == "paralyze") return true;
            return false;
        }

        private static Side InitSide(IReadOnlyList<string> deckIds, CardPool pool, Random rng)
        {
            var specs = new List<BattleCardSpec>(20);
            if (deckIds != null)
            {
                foreach (var id in deckIds)
                    specs.Add(Resolve(pool?.Find(id)));
            }
            while (specs.Count < 20)
                specs.Add(Resolve(null));

            var side = new Side { Deck = specs };
            for (int mulligan = 0; mulligan < 8; mulligan++)
            {
                side.Hand.Clear();
                side.Deck = specs.ToList();
                Shuffle(side.Deck, rng);
                for (int i = 0; i < 5; i++) DrawOne(side);
                if (side.Hand.Any(IsBasicPokemon) || !side.Deck.Any(IsBasicPokemon) && !side.Hand.Any(s => s.IsPokemon))
                    break;
            }
            if (!side.Hand.Any(CanOpen) && side.Deck.Any(CanOpen))
            {
                int idx = side.Deck.FindIndex(CanOpen);
                side.Hand.Add(side.Deck[idx]);
                side.Deck.RemoveAt(idx);
            }
            if (side.Hand.Count > 0)
            {
                int bestIdx = BestOpenIndex(side.Hand);
                if (bestIdx >= 0)
                {
                    var lead = side.Hand[bestIdx];
                    side.Hand.RemoveAt(bestIdx);
                    side.Active = Place(lead, 0);
                }
            }
            FillBench(side, 0);
            return side;
        }

        private static void Shuffle(List<BattleCardSpec> cards, Random rng)
        {
            if (cards == null || rng == null) return;
            for (int i = cards.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (cards[i], cards[j]) = (cards[j], cards[i]);
            }
        }

        private static bool IsBasicPokemon(BattleCardSpec spec) =>
            spec.IsPokemon && (string.IsNullOrEmpty(spec.Stage) || spec.Stage == "basic");

        private static bool CanOpen(BattleCardSpec spec) =>
            spec.IsPokemon && (IsBasicPokemon(spec) || spec.Stage == "stage1" || spec.Stage == "stage2");

        private static int BestOpenIndex(List<BattleCardSpec> hand)
        {
            int bestIdx = -1;
            int bestScore = int.MinValue;
            bool anyBasic = hand.Any(IsBasicPokemon);
            for (int i = 0; i < hand.Count; i++)
            {
                var s = hand[i];
                if (!s.IsPokemon) continue;
                if (anyBasic && !IsBasicPokemon(s)) continue;
                int sc = s.MaxHp + s.Atk - s.Cost * 25;
                if (sc > bestScore) { bestScore = sc; bestIdx = i; }
            }
            return bestIdx;
        }

        private static Unit Place(BattleCardSpec spec, int turn)
        {
            if (!spec.IsPokemon) BattleDebug.FieldedNonPokemon++;
            return new Unit { Spec = spec, Hp = spec.MaxHp, TurnPlayed = turn };
        }

        private static void DrawOne(Side side)
        {
            if (side.Deck.Count == 0) return;
            int last = side.Deck.Count - 1;
            side.Hand.Add(side.Deck[last]);
            side.Deck.RemoveAt(last);
        }

        private static void PlayTrainers(Side me, Side foe, Random rng)
        {
            if (!me.SupporterPlayed)
            {
                int idx = me.Hand.FindIndex(c => c.Category == "supporter");
                if (idx >= 0)
                {
                    var card = me.Hand[idx];
                    me.Hand.RemoveAt(idx);
                    PlayCardEffect(me, foe, card, rng, "on_play");
                    me.SupporterPlayed = true;
                    me.SupportersThisTurn++;
                    BattleDebug.SupportersPlayed++;
                }
            }
            for (int i = 0; i < me.Hand.Count;)
            {
                var card = me.Hand[i];
                if (card.Category == "item" || card.Category == "stadium")
                {
                    me.Hand.RemoveAt(i);
                    PlayCardEffect(me, foe, card, rng, "on_play");
                    BattleDebug.ItemsPlayed++;
                    continue;
                }
                i++;
            }
            if (!me.EnergyPlayed)
            {
                int idx = me.Hand.FindIndex(c => c.Category == "energy");
                if (idx >= 0)
                {
                    var card = me.Hand[idx];
                    me.Hand.RemoveAt(idx);
                    PlayCardEffect(me, foe, card, rng, "on_play");
                    me.EnergyPlayed = true;
                }
            }
        }

        private static void PlayCardEffect(Side me, Side foe, BattleCardSpec card, Random rng, string trigger)
        {
            var board = new EffectBoard { Me = me, Foe = foe, Rng = rng, AttackDamage = 0 };
            var script = EffectCatalog.Resolve(card.Id, card.Category, trigger);
            EffectVM.Execute(script, board);
            if (board.AttackDamage != 0) me.TurnBoost += board.AttackDamage;
        }

        private static bool MatchesSearch(BattleCardSpec spec, string category, string stage)
        {
            if (string.IsNullOrEmpty(spec.Id)) return false;
            if (!string.IsNullOrEmpty(category) && spec.Category != category) return false;
            if (string.IsNullOrEmpty(stage)) return spec.IsPokemon;
            if (stage == "basic") return IsBasicPokemon(spec);
            if (stage == "evo" || stage == "evolution")
                return spec.IsPokemon && (spec.Stage == "stage1" || spec.Stage == "stage2");
            return spec.Stage == stage;
        }

        private static void HealSide(Side side, int amount)
        {
            Unit target = null;
            if (side.Active != null && side.Active.Alive && side.Active.Hp < side.Active.Spec.MaxHp)
                target = side.Active;
            foreach (var b in side.Bench)
            {
                if (!b.Alive || b.Hp >= b.Spec.MaxHp) continue;
                if (target == null || (b.Spec.MaxHp - b.Hp) > (target.Spec.MaxHp - target.Hp))
                    target = b;
            }
            if (target == null) target = side.Active;
            if (target == null || !target.Alive) return;
            target.Hp = Math.Min(target.Spec.MaxHp, target.Hp + amount);
        }

        private static void Gust(Side foe, Side me)
        {
            if (foe.Bench.Count == 0) return;
            int bestIdx = -1;
            int bestScore = int.MinValue;
            for (int i = 0; i < foe.Bench.Count; i++)
            {
                var b = foe.Bench[i];
                if (!b.Alive) continue;
                int sc = (b.Spec.MaxHp - b.Hp) * 3 + (WeaknessHit(me.Active, b) ? 40 : 0) - b.Hp;
                if (sc > bestScore) { bestScore = sc; bestIdx = i; }
            }
            if (bestIdx < 0 || foe.Active == null) return;
            var pulled = foe.Bench[bestIdx];
            foe.Bench[bestIdx] = foe.Active;
            foe.Active = pulled;
        }

        private static void SwitchSelf(Side me, Side foe)
        {
            if (me.Active == null || me.Bench.Count == 0) return;
            int bestIdx = -1;
            int bestScore = int.MinValue;
            for (int i = 0; i < me.Bench.Count; i++)
            {
                var b = me.Bench[i];
                if (!b.Alive) continue;
                int sc = b.Hp + (b.Energy >= b.Spec.Cost ? 80 : b.Energy * 25)
                       + (WeaknessHit(b, foe.Active) ? 40 : 0);
                if (sc > bestScore) { bestScore = sc; bestIdx = i; }
            }
            if (bestIdx < 0) return;
            var old = me.Active;
            me.Active = me.Bench[bestIdx];
            me.Bench[bestIdx] = old;
        }

        private static Unit PickEnergyTarget(Side me, Side foe, string target)
        {
            if (target == "self_active") return me.Active != null && me.Active.Alive ? me.Active : null;
            Unit best = me.Active != null && me.Active.Alive ? me.Active : null;
            int bestNeed = best != null ? Math.Max(0, best.Spec.Cost - best.Energy) : -1;
            foreach (var b in me.Bench)
            {
                if (!b.Alive) continue;
                int need = Math.Max(0, b.Spec.Cost - b.Energy);
                if (best == null || need > bestNeed || (need == bestNeed && b.Spec.IsAce && !best.Spec.IsAce))
                {
                    best = b;
                    bestNeed = need;
                }
            }
            return best;
        }

        private static void FillBench(Side side, int turn)
        {
            while (side.Bench.Count < MaxBench && side.Hand.Count > 0)
            {
                int bestIdx = -1;
                int bestScore = int.MinValue;
                bool anyBasic = side.Hand.Any(IsBasicPokemon);
                for (int i = 0; i < side.Hand.Count; i++)
                {
                    var s = side.Hand[i];
                    if (!s.IsPokemon) continue;
                    if (anyBasic && !IsBasicPokemon(s)) continue;
                    if (!anyBasic && !CanOpen(s)) continue;
                    int sc = (s.IsAce ? 60 : 0) + s.MaxHp + s.Atk;
                    if (sc > bestScore) { bestScore = sc; bestIdx = i; }
                }
                if (bestIdx < 0) break;
                var pick = side.Hand[bestIdx];
                side.Hand.RemoveAt(bestIdx);
                side.Bench.Add(Place(pick, turn));
            }
        }

        private static bool MatchesPredecessor(Unit unit, string evolvesFrom)
        {
            if (unit == null || !unit.Alive || string.IsNullOrEmpty(evolvesFrom)) return false;
            if (unit.Spec.Id == evolvesFrom) return true;
            string name = unit.Spec.Name ?? "";
            if (name == evolvesFrom) return true;
            if (name.EndsWith("ex", StringComparison.OrdinalIgnoreCase))
            {
                string trimmed = name.Substring(0, name.Length - 2).Trim();
                if (trimmed == evolvesFrom) return true;
            }
            return false;
        }

        private static void TryEvolve(Side side, int turn)
        {
            EvolveSlot(side, true, turn);
            for (int i = 0; i < side.Bench.Count; i++)
                EvolveSlot(side, false, turn, i);
        }

        private static void EvolveSlot(Side side, bool active, int turn, int benchIdx = -1)
        {
            var unit = active ? side.Active : (benchIdx >= 0 && benchIdx < side.Bench.Count ? side.Bench[benchIdx] : null);
            if (unit == null || !unit.Alive || unit.TurnPlayed >= turn) return;
            int bestIdx = -1;
            int bestScore = int.MinValue;
            for (int i = 0; i < side.Hand.Count; i++)
            {
                var card = side.Hand[i];
                if (!card.IsPokemon || string.IsNullOrEmpty(card.EvolvesFrom)) continue;
                if (!MatchesPredecessor(unit, card.EvolvesFrom)) continue;
                int sc = card.MaxHp + card.Atk + (card.IsAce ? 40 : 0);
                if (sc > bestScore) { bestScore = sc; bestIdx = i; }
            }
            if (bestIdx < 0) return;
            var evo = side.Hand[bestIdx];
            side.Hand.RemoveAt(bestIdx);
            int damage = unit.Spec.MaxHp - unit.Hp;
            int energy = unit.Energy;
            unit.Spec = evo;
            unit.Hp = evo.MaxHp - damage;
            unit.TurnPlayed = turn;
            BattleDebug.Evolutions++;
            if (unit.Hp <= 0) unit.Hp = 0;
            if (unit.Energy == energy && (unit.Hp == 0 || unit.Spec.MaxHp - unit.Hp == damage))
                BattleDebug.EvolvePreserved++;
        }

        private static void AttachEnergy(Side me, Side foe)
        {
            if (me.Active != null && me.Active.Alive && me.Active.Energy < me.Active.Spec.Cost)
            {
                me.Active.Energy++;
                return;
            }
            Unit best = null;
            int bestPriority = int.MinValue;
            foreach (var b in me.Bench)
            {
                if (!b.Alive) continue;
                int need = Math.Max(0, b.Spec.Cost - b.Energy);
                int prio = (need > 0 ? 100 - need * 25 : 10) + (b.Spec.IsAce ? 40 : 0)
                         + (WeaknessHit(b, foe.Active) ? 35 : 0) + b.Spec.Atk / 2;
                if (prio > bestPriority) { bestPriority = prio; best = b; }
            }
            if (best != null) best.Energy++;
            else if (me.Active != null && me.Active.Alive) me.Active.Energy++;
        }

        private static void TryRetreat(Side me, Side foe)
        {
            if (me.Active == null || !me.Active.Alive || me.Bench.Count == 0) return;
            int cost = me.Active.Spec.RetreatCost > 0 ? me.Active.Spec.RetreatCost : 1;
            if (me.Active.Energy < cost) return;
            bool lowHp = me.Active.Hp * 10 <= me.Active.Spec.MaxHp * 4 || me.Active.Hp <= 40;
            if (!lowHp) return;

            int bestIdx = -1;
            int bestScore = int.MinValue;
            for (int i = 0; i < me.Bench.Count; i++)
            {
                var b = me.Bench[i];
                if (!b.Alive || b.Hp * 10 < b.Spec.MaxHp * 7) continue;
                int sc = b.Hp + (b.Energy >= b.Spec.Cost ? 80 : b.Energy * 25)
                       + (WeaknessHit(b, foe.Active) ? 40 : 0);
                if (sc > bestScore) { bestScore = sc; bestIdx = i; }
            }
            if (bestIdx < 0) return;

            me.Active.Energy -= cost;
            var oldActive = me.Active;
            me.Active = me.Bench[bestIdx];
            me.Bench[bestIdx] = oldActive;
        }

        private static void ExecuteAttack(Side me, Side foe, Random rng)
        {
            var atk = me.Active;
            var def = foe.Active;
            int dmg = atk.Spec.Atk + me.TurnBoost;
            if (WeaknessHit(atk, def)) dmg += WeaknessBonus;
            if (atk.Status == "confusion" && rng.Next(2) == 0)
            {
                atk.Hp -= 20;
                return;
            }
            var board = new EffectBoard
            {
                Me = me,
                Foe = foe,
                Rng = rng,
                AttackDamage = dmg
            };
            var script = EffectCatalog.Resolve(atk.Spec.Id, "pokemon", "on_attack");
            EffectVM.Execute(script, board);
            BattleDebug.AttacksResolved++;
        }

        private static bool PromoteBest(Side side, Side foe, int turn)
        {
            side.Bench.RemoveAll(b => !b.Alive);
            if (side.Active != null && !side.Active.Alive) side.Active = null;
            if (side.Bench.Count == 0)
            {
                FillBench(side, turn);
                if (side.Bench.Count == 0)
                {
                    int idx = BestOpenIndex(side.Hand);
                    if (idx < 0) return false;
                    var pick = side.Hand[idx];
                    side.Hand.RemoveAt(idx);
                    side.Active = Place(pick, turn);
                    return true;
                }
            }
            int bestIdx = 0;
            int bestScore = int.MinValue;
            for (int i = 0; i < side.Bench.Count; i++)
            {
                var b = side.Bench[i];
                int sc = (b.Energy >= b.Spec.Cost ? 100 : b.Energy * 30) + b.Hp
                       + (WeaknessHit(b, foe.Active) ? 40 : 0);
                if (sc > bestScore) { bestScore = sc; bestIdx = i; }
            }
            side.Active = side.Bench[bestIdx];
            side.Bench.RemoveAt(bestIdx);
            return side.Active != null && side.Active.Spec.IsPokemon;
        }
    }
}
