using System;
using System.Collections.Generic;
using System.Linq;

namespace DeepSpaceYGO
{
    internal enum EffectTag
    {
        none,
        heavy_hit,
        heal_self,
        aoe_bench,
        shield,
        coin_burst
    }

    internal readonly struct BattleCardSpec
    {
        public readonly string Id;
        public readonly string Name;
        public readonly string Type;
        public readonly int MaxHp;
        public readonly int Atk;
        public readonly int Cost;
        public readonly bool IsAce;
        public readonly EffectTag Effect;

        public BattleCardSpec(string id, string name, string type, int maxHp, int atk, int cost, bool isAce, EffectTag effect)
        {
            Id = id; Name = name; Type = type;
            MaxHp = maxHp; Atk = atk; Cost = cost;
            IsAce = isAce; Effect = effect;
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
    /// 轻量级 Pocket 快速规则 AI 对战引擎：
    /// 20 张卡组、每回合自动 +1 能量、1 战斗位 + 最多 3 备战位、属性克制 +20、普通 1 分 / ex·高罕 2 分、先拿 3 分胜。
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
            public int Shield;
            public bool Alive => Hp > 0;
        }

        private sealed class Side
        {
            public List<BattleCardSpec> Deck;
            public List<BattleCardSpec> Hand = new List<BattleCardSpec>(8);
            public Unit Active;
            public List<Unit> Bench = new List<Unit>(MaxBench);
            public int Points;
            public int TotalHp => (Active != null && Active.Alive ? Active.Hp : 0) + Bench.Where(b => b.Alive).Sum(b => b.Hp);
        }

        internal static BattleCardSpec BuildSpec(Card card)
        {
            if (card == null)
                return new BattleCardSpec("fallback", "训练卡", "无", 80, 30, 1, false, EffectTag.none);

            int rank = CardPool.Rank(card); // 0=C,1=U,2=R,3=RR,4=AR,5=SR,6=SAR,7=UR
            bool isEx = !string.IsNullOrEmpty(card.Name) &&
                        card.Name.IndexOf("ex", StringComparison.OrdinalIgnoreCase) >= 0;
            bool isAce = isEx || rank >= 2;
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

            EffectTag effect;
            int roll = (int)((h >> 8) % 10);
            if (rank <= 1 && roll < 5) effect = EffectTag.none;
            else
            {
                effect = (EffectTag)(((h >> 12) % 6));
                if (effect == EffectTag.heavy_hit && cost < 3) cost++;
            }
            string type = string.IsNullOrEmpty(card.Type) ? "无" : card.Type;
            return new BattleCardSpec(card.Id, card.Name, type, hp, atk, cost, isAce, effect);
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

        internal static BattleMatchResult Simulate(IReadOnlyList<string> deckA, IReadOnlyList<string> deckB, CardPool pool, Random rng)
        {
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
                    if (!PromoteBest(me, foe)) break;
                }
                if (foe.Active == null || !foe.Active.Alive)
                {
                    if (!PromoteBest(foe, me)) break;
                }

                // 1. Draw 1 card
                DrawOne(me);
                // 2. Fill bench up to 3 (prefer higher HP / ace)
                FillBench(me);
                // 3. Auto-generate 1 energy and attach greedily
                AttachEnergy(me, foe);
                // 4. Retreat if active is low HP and a healthier bench unit is ready
                TryRetreat(me, foe);
                // 5. Attack if energy >= cost (skip turn-1 first-mover attack restriction kept lightweight: turn > 1 or cost <= energy)
                if (me.Active != null && me.Active.Alive && me.Active.Energy >= me.Active.Spec.Cost && foe.Active != null && foe.Active.Alive)
                {
                    ExecuteAttack(me, foe, rng);
                }

                // Check KO / empty board
                if (foe.Active != null && !foe.Active.Alive)
                {
                    me.Points += foe.Active.Spec.IsAce ? 2 : 1;
                    foe.Active = null;
                    if (me.Points >= WinPoints) break;
                    if (!PromoteBest(foe, me))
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

        private static Side InitSide(IReadOnlyList<string> deckIds, CardPool pool, Random rng)
        {
            var specs = new List<BattleCardSpec>(20);
            if (deckIds != null)
            {
                foreach (var id in deckIds)
                    specs.Add(BuildSpec(pool?.Find(id)));
            }
            while (specs.Count < 20)
                specs.Add(BuildSpec(null));

            // Shuffle deck
            for (int i = specs.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (specs[i], specs[j]) = (specs[j], specs[i]);
            }

            var side = new Side { Deck = specs };
            for (int i = 0; i < 5; i++) DrawOne(side);
            // Put best low-cost / high-HP starter on Active, then fill bench
            if (side.Hand.Count > 0)
            {
                int bestIdx = 0;
                int bestScore = int.MinValue;
                for (int i = 0; i < side.Hand.Count; i++)
                {
                    var s = side.Hand[i];
                    int sc = s.MaxHp + s.Atk - s.Cost * 25;
                    if (sc > bestScore) { bestScore = sc; bestIdx = i; }
                }
                var lead = side.Hand[bestIdx];
                side.Hand.RemoveAt(bestIdx);
                side.Active = new Unit { Spec = lead, Hp = lead.MaxHp };
            }
            FillBench(side);
            return side;
        }

        private static void DrawOne(Side side)
        {
            if (side.Deck.Count == 0) return;
            int last = side.Deck.Count - 1;
            side.Hand.Add(side.Deck[last]);
            side.Deck.RemoveAt(last);
        }

        private static void FillBench(Side side)
        {
            while (side.Bench.Count < MaxBench && side.Hand.Count > 0)
            {
                int bestIdx = 0;
                int bestScore = int.MinValue;
                for (int i = 0; i < side.Hand.Count; i++)
                {
                    var s = side.Hand[i];
                    int sc = (s.IsAce ? 60 : 0) + s.MaxHp + s.Atk;
                    if (sc > bestScore) { bestScore = sc; bestIdx = i; }
                }
                var pick = side.Hand[bestIdx];
                side.Hand.RemoveAt(bestIdx);
                side.Bench.Add(new Unit { Spec = pick, Hp = pick.MaxHp });
            }
        }

        private static void AttachEnergy(Side me, Side foe)
        {
            // Priority 1: Active if it still needs energy to attack and isn't about to die
            if (me.Active != null && me.Active.Alive && me.Active.Energy < me.Active.Spec.Cost)
            {
                me.Active.Energy++;
                return;
            }
            // Priority 2: Bench unit closest to attack cost (prefer ace / type advantage / high atk)
            Unit best = null;
            int bestPriority = int.MinValue;
            string foeType = foe.Active?.Spec.Type ?? "";
            foreach (var b in me.Bench)
            {
                if (!b.Alive) continue;
                int need = Math.Max(0, b.Spec.Cost - b.Energy);
                int prio = (need > 0 ? 100 - need * 25 : 10) + (b.Spec.IsAce ? 40 : 0)
                         + (HasAdvantage(b.Spec.Type, foeType) ? 35 : 0) + b.Spec.Atk / 2;
                if (prio > bestPriority) { bestPriority = prio; best = b; }
            }
            if (best != null) best.Energy++;
            else if (me.Active != null && me.Active.Alive) me.Active.Energy++;
        }

        private static void TryRetreat(Side me, Side foe)
        {
            if (me.Active == null || !me.Active.Alive || me.Active.Energy < 1 || me.Bench.Count == 0) return;
            bool lowHp = me.Active.Hp * 10 <= me.Active.Spec.MaxHp * 4 || me.Active.Hp <= 40;
            if (!lowHp) return;

            int bestIdx = -1;
            int bestScore = int.MinValue;
            string foeType = foe.Active?.Spec.Type ?? "";
            for (int i = 0; i < me.Bench.Count; i++)
            {
                var b = me.Bench[i];
                if (!b.Alive || b.Hp * 10 < b.Spec.MaxHp * 7) continue;
                int sc = b.Hp + (b.Energy >= b.Spec.Cost ? 80 : b.Energy * 25)
                       + (HasAdvantage(b.Spec.Type, foeType) ? 40 : 0);
                if (sc > bestScore) { bestScore = sc; bestIdx = i; }
            }
            if (bestIdx < 0) return;

            me.Active.Energy -= 1;
            var oldActive = me.Active;
            me.Active = me.Bench[bestIdx];
            me.Bench[bestIdx] = oldActive;
        }

        private static void ExecuteAttack(Side me, Side foe, Random rng)
        {
            var atk = me.Active;
            var def = foe.Active;
            int dmg = atk.Spec.Atk;
            if (HasAdvantage(atk.Spec.Type, def.Spec.Type)) dmg += WeaknessBonus;

            switch (atk.Spec.Effect)
            {
                case EffectTag.heavy_hit:
                    dmg += 20;
                    break;
                case EffectTag.coin_burst:
                    if (rng.Next(2) == 1) dmg += 30;
                    break;
                case EffectTag.shield:
                    atk.Shield = 20;
                    break;
            }

            if (def.Shield > 0)
            {
                dmg = Math.Max(10, dmg - def.Shield);
                def.Shield = 0;
            }
            def.Hp -= dmg;

            if (atk.Spec.Effect == EffectTag.heal_self && atk.Alive)
                atk.Hp = Math.Min(atk.Spec.MaxHp, atk.Hp + 20);

            if (atk.Spec.Effect == EffectTag.aoe_bench && foe.Bench.Count > 0)
            {
                var targetBench = foe.Bench.FirstOrDefault(b => b.Alive);
                if (targetBench != null)
                {
                    targetBench.Hp -= 20;
                    if (!targetBench.Alive)
                    {
                        me.Points += targetBench.Spec.IsAce ? 2 : 1;
                        foe.Bench.Remove(targetBench);
                    }
                }
            }
        }

        private static bool PromoteBest(Side side, Side foe)
        {
            side.Bench.RemoveAll(b => !b.Alive);
            if (side.Bench.Count == 0)
            {
                FillBench(side);
                if (side.Bench.Count == 0) return false;
            }
            int bestIdx = 0;
            int bestScore = int.MinValue;
            string foeType = foe.Active?.Spec.Type ?? "";
            for (int i = 0; i < side.Bench.Count; i++)
            {
                var b = side.Bench[i];
                int sc = (b.Energy >= b.Spec.Cost ? 100 : b.Energy * 30) + b.Hp
                       + (HasAdvantage(b.Spec.Type, foeType) ? 40 : 0);
                if (sc > bestScore) { bestScore = sc; bestIdx = i; }
            }
            side.Active = side.Bench[bestIdx];
            side.Bench.RemoveAt(bestIdx);
            return true;
        }
    }
}
