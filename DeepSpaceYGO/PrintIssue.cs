using System;
using System.Collections.Generic;
using System.Globalization;

namespace DeepSpaceYGO
{
    internal enum PrintKind : byte
    {
        Standard = 0,
        Holographic = 1,
        Rainbow = 2,
        Starlight = 3
    }

    /// <summary>
    /// Data-driven special print issuance. Rank odds stay on the existing draw;
    /// this only rolls a persistent print after the card and base rank exist.
    /// </summary>
    internal static class PrintIssue
    {
        internal struct Row
        {
            public string CardId;
            public int Rank;
            public PrintKind Print;
            public float Weight;
            public float PriceMult;
            public bool Enabled;
        }

        static readonly List<Row> rows = new List<Row>();
        static float chance = 0.10f;
        static readonly float[] premium = { 1f, 1.25f, 1.30f, 1.35f };

        public static float Chance => chance;
        public static IReadOnlyList<Row> Rows => rows;

        public static void Load(string csv)
        {
            rows.Clear();
            chance = 0.10f;
            premium[0] = 1f;
            premium[1] = 1.25f;
            premium[2] = 1.30f;
            premium[3] = 1.35f;
            if (string.IsNullOrWhiteSpace(csv)) return;
            var lines = csv.TrimStart('\uFEFF').Replace("\r", "").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;
                if (line[0] == '#')
                {
                    ReadConfig(line.Substring(1).Trim());
                    continue;
                }
                if (line.StartsWith("card_id", StringComparison.OrdinalIgnoreCase)) continue;
                var f = line.Split(',');
                if (f.Length < 6) continue;
                var print = Parse(f[2]);
                if (print == PrintKind.Standard) continue;
                if (!int.TryParse(f[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int rank)) continue;
                float weight = 1f, price = DefaultPremium(print);
                float.TryParse(f[3].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out weight);
                float.TryParse(f[4].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out price);
                bool enabled = f[5].Trim() != "0" && !f[5].Trim().Equals("false", StringComparison.OrdinalIgnoreCase);
                rows.Add(new Row
                {
                    CardId = f[0].Trim(),
                    Rank = rank,
                    Print = print,
                    Weight = weight <= 0f ? 1f : weight,
                    PriceMult = price <= 0f ? DefaultPremium(print) : price,
                    Enabled = enabled
                });
                if (print == PrintKind.Holographic) premium[1] = price <= 0f ? premium[1] : price;
                else if (print == PrintKind.Rainbow) premium[2] = price <= 0f ? premium[2] : price;
                else if (print == PrintKind.Starlight) premium[3] = price <= 0f ? premium[3] : price;
            }
        }

        static void ReadConfig(string line)
        {
            int eq = line.IndexOf('=');
            if (eq < 0) eq = line.IndexOf(',');
            if (eq <= 0) return;
            string key = line.Substring(0, eq).Trim();
            string val = line.Substring(eq + 1).Trim();
            if (key.Equals("chance", StringComparison.OrdinalIgnoreCase) &&
                float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out float c))
                chance = Math.Max(0f, Math.Min(1f, c));
        }

        public static PrintKind Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return PrintKind.Standard;
            switch (text.Trim().ToUpperInvariant())
            {
                case "H":
                case "HOLO":
                case "HOLOGRAPHIC":
                case "HR": return PrintKind.Holographic;
                case "R":
                case "RAINBOW":
                case "CR": return PrintKind.Rainbow;
                case "S":
                case "STAR":
                case "STARLIGHT": return PrintKind.Starlight;
                default: return PrintKind.Standard;
            }
        }

        public static string Code(PrintKind print)
        {
            switch (print)
            {
                case PrintKind.Holographic: return "H";
                case PrintKind.Rainbow: return "R";
                case PrintKind.Starlight: return "S";
                default: return "";
            }
        }

        public static string Label(PrintKind print)
        {
            switch (print)
            {
                case PrintKind.Holographic: return "全息";
                case PrintKind.Rainbow: return "彩虹闪";
                case PrintKind.Starlight: return "星闪";
                default: return "";
            }
        }

        public static float DefaultPremium(PrintKind print) =>
            premium[Math.Max(0, Math.Min(premium.Length - 1, (int)print))];

        public static float Premium(Card card)
        {
            if (card == null || card.Print == PrintKind.Standard) return 1f;
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                if (row.Enabled && row.CardId == card.Id && row.Rank == CardPool.Rank(card) && row.Print == card.Print)
                    return row.PriceMult;
            }
            return DefaultPremium(card.Print);
        }

        public static bool Eligible(Card card, out PrintKind print, out float weight)
        {
            print = PrintKind.Standard;
            weight = 0f;
            if (card == null) return false;
            int rank = CardPool.Rank(card);
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                if (!row.Enabled || row.CardId != card.Id || row.Rank != rank) continue;
                print = row.Print;
                weight = row.Weight;
                return true;
            }
            return false;
        }

        public static Card Assign(Card card, Random random) => Assign(card, random, 1f);

        public static Card Assign(Card card, Random random, float chanceMult)
        {
            if (card == null || random == null || card.Print != PrintKind.Standard) return card;
            if (!Eligible(card, out var print, out float weight)) return card;
            float p = LuckyMilestone.BoostPrintChance(chance * weight, chanceMult);
            if (random.NextDouble() >= p) return card;
            return card.WithPrint(print);
        }

        public static Card[] AssignPack(Card[] pack, Random random) => AssignPack(pack, random, 1f);

        public static Card[] AssignPack(Card[] pack, Random random, float chanceMult)
        {
            if (pack == null) return pack;
            for (int i = 0; i < pack.Length; i++)
                pack[i] = Assign(pack[i], random, chanceMult);
            return pack;
        }
    }
}
