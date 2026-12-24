using System;
using System.Collections.Generic;
using System.Linq;

namespace DeepSpaceTCG
{
    internal sealed class Market
    {
        public const string Pack = "deep_space_tcg.booster";
        public const string Pack151 = "deep_space_tcg.booster_151";
        public const string PremiumPack = "deep_space_tcg.premium_booster";
        public const string SrPack = "deep_space_tcg.sr_booster";
        public const int SrPackPrice = 3000;
        public const string FoilToken = "deep_space_tcg.foil_token";
        public const string LuckyCard = "deep_space_tcg.lucky_card";
        public const string Prefix = "deep_space_tcg.card.";
        public readonly int PackPrice;
        private readonly int[] percent;
        public Market(string csv = "pack_price,hotPercent,coldPercent,bannedPercent\n100,300,50,200")
        {
            var rows = csv?.Trim().TrimStart('\uFEFF').Replace("\r", "").Split('\n');
            if (rows == null || rows.Length != 2 || rows[0] != "pack_price,hotPercent,coldPercent,bannedPercent")
                throw new FormatException("market.csv: invalid header");
            var v = Array.ConvertAll(rows[1].Split(','), int.Parse);
            if (v.Length != 4 || v[0] < 1 || v[1] <= 100 || v[2] < 1 || v[2] >= 100 || v[3] <= 100)
                throw new FormatException("market.csv: invalid price or premium");
            PackPrice = v[0];
            percent = new[] { 100, v[3], v[1], v[2] };
        }

        public static string Label(Status status) => status switch
        {
            Status.Banned => L.Ui("Market.ban"),
            Status.Hot => L.Ui("Market.hot"),
            Status.Cold => L.Ui("Market.cold"),
            _ => L.Ui("Market.normal")
        };

        public int Premium(Status status) => checked(percent[(int)status] * 100);

        public int Price(Card card, int premium) => card == null ? PackPrice :
            (int)Math.Max(1L, Math.Min(int.MaxValue, ((long)card.BasePrice * premium + 5000) / 10000));
        public static IEnumerable<string> Summary(IEnumerable<Card> cards)
        {
            foreach (var group in cards.GroupBy(c => c.Rarity).OrderByDescending(g => CardPool.Rank(g.First())))
            {
                string star = CardPool.Rank(group.First()) >= 4 ? "★ " : "";
                yield return $"{star}{group.Key} ×{group.Count()}";
                foreach (var copies in group.GroupBy(c => c.Id))
                    yield return $"    {copies.First().Name} ×{copies.Count()}";
            }
        }
    }
}


