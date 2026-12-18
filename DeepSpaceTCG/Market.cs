using System;
using System.Collections.Generic;
using System.Linq;

namespace DeepSpaceTCG
{
    internal sealed class Market
    {
        public const string Pack = "deep_space_tcg.booster";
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
            Status.Banned => "本周禁卡",
            Status.Hot => "冠军热门",
            Status.Cold => "垫底冷门",
            _ => "普通"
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


