using System;
using System.Collections.Generic;

namespace DeepSpaceTCG
{
    internal interface IEffectBoard
    {
        Random Rng { get; }
        int AttackDamage { get; set; }
        bool LastHeads { get; set; }
        void Draw(int count);
        void Heal(int amount, string target);
        void Search(string category, string stage);
        void SwitchSelf();
        void GustSwitch();
        void AddEnergy(int count, string target);
        void DiscardEnergy(int count, string target);
        void Damage(int amount, string target);
        void ApplyStatus(string status, string target);
        bool EvalCond(string cond);
    }

    /// <summary>
    /// Single battle-effect interpreter. Every card effect resolves here.
    /// </summary>
    internal static class EffectVM
    {
        internal static int Executed;
        internal static int DefaultResolves;
        internal static int DedicatedResolves;

        internal static void ResetStats()
        {
            Executed = DefaultResolves = DedicatedResolves = 0;
        }

        internal static void Execute(EffectScript script, IEffectBoard board)
        {
            if (script == null || board == null) return;
            Executed++;
            if (script.Id != null && script.Id.StartsWith("__default_", StringComparison.Ordinal))
                DefaultResolves++;
            else DedicatedResolves++;
            Run(script.Actions, board, 0);
        }

        static void Run(List<EffectAction> actions, IEffectBoard board, int depth)
        {
            if (actions == null || depth > 8) return;
            foreach (var action in actions)
            {
                if (action == null || string.IsNullOrEmpty(action.Op)) continue;
                switch (action.Op)
                {
                    case "damage":
                        board.Damage(ResolveAmount(action, board), action.Target ?? "foe_active");
                        BattleDebug.DamageEffects++;
                        break;
                    case "heal":
                        board.Heal(action.Amount > 0 ? action.Amount : 20, action.Target ?? "self_heal");
                        BattleDebug.HealEffects++;
                        break;
                    case "mod_damage":
                        board.AttackDamage += action.Amount;
                        BattleDebug.BoostEffects++;
                        break;
                    case "draw":
                        board.Draw(action.Count > 0 ? action.Count : 1);
                        BattleDebug.DrawEffects++;
                        break;
                    case "search":
                        board.Search(action.Category ?? "pokemon", action.Stage ?? "basic");
                        BattleDebug.SearchEffects++;
                        break;
                    case "switch_self":
                        board.SwitchSelf();
                        BattleDebug.SwitchEffects++;
                        break;
                    case "gust_switch":
                        board.GustSwitch();
                        BattleDebug.SwitchEffects++;
                        break;
                    case "add_energy":
                        board.AddEnergy(action.Count > 0 ? action.Count : 1, action.Target ?? "self_best");
                        BattleDebug.EnergyPlays++;
                        break;
                    case "discard_energy":
                        board.DiscardEnergy(action.Count > 0 ? action.Count : 1, action.Target ?? "foe_active");
                        break;
                    case "apply_status":
                        board.ApplyStatus(action.Status ?? "poison", action.Target ?? "foe_active");
                        BattleDebug.StatusEffects++;
                        break;
                    case "coin":
                        Flip(action, board, depth);
                        BattleDebug.CoinEffects++;
                        break;
                    case "if_cond":
                        Run(board.EvalCond(action.Cond) ? action.Then : action.Else, board, depth + 1);
                        BattleDebug.CondEffects++;
                        break;
                }
            }
        }

        static void Flip(EffectAction action, IEffectBoard board, int depth)
        {
            if (action.PerHeads)
            {
                int heads = 0;
                while (board.Rng.Next(2) == 1)
                {
                    heads++;
                    board.LastHeads = true;
                    Run(action.OnHeads, board, depth + 1);
                    if (heads >= 8) break;
                }
                if (heads == 0)
                {
                    board.LastHeads = false;
                    Run(action.OnTails, board, depth + 1);
                }
                return;
            }
            bool headsOnce = board.Rng.Next(2) == 1;
            board.LastHeads = headsOnce;
            Run(headsOnce ? action.OnHeads : action.OnTails, board, depth + 1);
        }

        static int ResolveAmount(EffectAction action, IEffectBoard board)
        {
            if (!string.IsNullOrEmpty(action.AmountRef) &&
                string.Equals(action.AmountRef, "attack", StringComparison.OrdinalIgnoreCase))
                return Math.Max(0, board.AttackDamage);
            return action.Amount;
        }
    }
}
