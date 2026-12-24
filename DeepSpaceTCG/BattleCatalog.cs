using System;
using System.Collections.Generic;

namespace DeepSpaceTCG
{
    internal sealed class BattleCardRow
    {
        public string Id;
        public string Category;
        public string Stage;
        public string EvolvesFrom;
        public int Hp;
        public string AtkName;
        public int AtkCost;
        public int AtkDmg;
        public string Weakness;
        public int RetreatCost;
        public bool IsPokemon => Category == "pokemon";
    }

    internal static class BattleCatalog
    {
        private static readonly Dictionary<string, BattleCardRow> rows =
            new Dictionary<string, BattleCardRow>(StringComparer.Ordinal);

        internal static int Count => rows.Count;

        internal static void Clear() => rows.Clear();

        internal static BattleCardRow Find(string id) =>
            id != null && rows.TryGetValue(id, out var row) ? row : null;

        internal static int Load(string csv)
        {
            rows.Clear();
            if (string.IsNullOrWhiteSpace(csv)) return 0;
            var lines = csv.TrimStart('\uFEFF').Replace("\r\n", "\n").Split('\n');
            if (lines.Length == 0) return 0;
            const string header = "id,category,stage,evolves_from,hp,atk_name,atk_cost,atk_dmg,weakness,retreat_cost";
            if (lines[0].Trim() != header) throw new FormatException("battle_cards.csv header");
            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;
                var f = line.Split(',');
                if (f.Length != 10 || f[0].Length == 0 || rows.ContainsKey(f[0])) continue;
                var row = new BattleCardRow
                {
                    Id = f[0],
                    Category = f[1],
                    Stage = f[2],
                    EvolvesFrom = f[3],
                    Hp = ParseInt(f[4]),
                    AtkName = f[5],
                    AtkCost = ParseInt(f[6]),
                    AtkDmg = ParseInt(f[7]),
                    Weakness = f[8],
                    RetreatCost = ParseInt(f[9], 1)
                };
                if (row.Category != "pokemon" && row.Category != "item" && row.Category != "supporter" &&
                    row.Category != "stadium" && row.Category != "energy")
                    continue;
                rows[row.Id] = row;
            }
            return rows.Count;
        }

        private static int ParseInt(string text, int fallback = 0) =>
            int.TryParse(text, out int value) ? value : fallback;
    }

    internal static class BattleDebug
    {
        internal static int FieldedNonPokemon;
        internal static int Evolutions;
        internal static int MaxSupportersInTurn;
        internal static int SupportersPlayed;
        internal static int ItemsPlayed;
        internal static int DrawEffects;
        internal static int HealEffects;
        internal static int SearchEffects;
        internal static int SwitchEffects;
        internal static int BoostEffects;
        internal static int EnergyPlays;
        internal static int EvolvePreserved;
        internal static int DamageEffects;
        internal static int StatusEffects;
        internal static int CoinEffects;
        internal static int CondEffects;
        internal static int FirstTurnAttacksBlocked;
        internal static int AttacksResolved;

        internal static void Reset()
        {
            FieldedNonPokemon = Evolutions = MaxSupportersInTurn = 0;
            SupportersPlayed = ItemsPlayed = DrawEffects = HealEffects = 0;
            SearchEffects = SwitchEffects = BoostEffects = EnergyPlays = 0;
            EvolvePreserved = DamageEffects = StatusEffects = CoinEffects = CondEffects = 0;
            FirstTurnAttacksBlocked = AttacksResolved = 0;
        }
    }
}
