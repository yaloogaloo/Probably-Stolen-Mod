using System;
using System.Linq;

namespace DeepSpaceTCG
{
    internal enum Role { Citizen, Fighter, Fan, Collector, Merchant, Duelist, Bankrupt, Hoarder }

    [Serializable]
    internal sealed class Visit
    {
        public Role role;
        public int budget;
        public string favorite;
        public string[] stock;
        public string Name => Title(role);
        public string DisplayName(string template) => Name;
        public bool Seller => role == Role.Merchant || role == Role.Duelist;

        public static string Title(Role role) => L.Npc(LocalizationManager.Rule(role).name_key);

        public static Visit Create(Role role, CardPool pool, Random rng)
        {
            var v = new Visit { role = role, stock = Array.Empty<string>() };
            switch (role)
            {
                case Role.Merchant:
                    v.stock = Enumerable.Repeat(Market.Pack, 6).ToArray();
                    break;
                case Role.Duelist:
                    v.stock = Enumerable.Range(0, 5).Select(_ =>
                    {
                        int r = rng.Next(10000);
                        int grade = r < 4200 ? 0 : r < 7600 ? 1 : r < 9200 ? 2 :
                            r < 9680 ? 3 : r < 9880 ? 4 : r < 9975 ? 5 : r < 9998 ? 6 : 7;
                        return Market.Prefix + pool.DrawGrade(grade, rng).Id;
                    }).ToArray();
                    break;
                case Role.Collector: v.budget = rng.Next(2000, 4501); break;
                case Role.Citizen: v.budget = rng.Next(150, 501); break;
                case Role.Hoarder:
                    v.budget = rng.Next(600, 1801);
                    var types = pool.Cards.Select(c => c.Type)
                        .Where(t => !string.IsNullOrEmpty(t) && t != "other" && t != "其")
                        .Distinct().ToArray();
                    if (types.Length > 0) v.favorite = types[rng.Next(types.Length)];
                    break;
                default:
                    v.budget = rng.Next(500, 1501);
                    if (role == Role.Fan)
                    {
                        // In the 531-card catalogue, C (except fossils), RR, AR and ex are Pokémon.
                        var names=pool.Cards.Where(c=>(c.Rarity=="C" && !c.Name.StartsWith("陈旧的") && !c.Name.StartsWith("陳舊的")) ||
                            c.Rarity=="RR" || c.Rarity=="AR" || c.Name.EndsWith("ex",StringComparison.OrdinalIgnoreCase))
                            .Select(c=>Family(c.Name)).Where(n=>n.Length>0).Distinct().ToArray();
                        if(names.Length>0) v.favorite=names[rng.Next(names.Length)];
                    }
                    break;
            }
            return v;
        }

        internal static string Family(string name)
        {
            if(string.IsNullOrWhiteSpace(name)) return "";
            name=name.Trim();
            if(name.EndsWith("ex",StringComparison.OrdinalIgnoreCase)) name=name.Substring(0,name.Length-2);
            foreach(var prefix in new[]{"超级","闪光","阿罗拉 ","奇树的","超級","閃光","阿羅拉 ","奇樹的"})
                if(name.StartsWith(prefix,StringComparison.Ordinal)) name=name.Substring(prefix.Length);
            return name.TrimEnd('X','Y').Split(' ')[0];
        }

        // 0 means refused. Percentages affect the live offer only.
        internal const int FanBonus = 900, StrengthBonus = 40;
        public int OfferPercent(Card card, Status status)
        {
            if (Seller) return 0;
            if (card == null) return (role==Role.Collector || role==Role.Hoarder) ? 0 : 100;
            if (role == Role.Bankrupt) return 0;
            if (status == Status.Banned && role != Role.Collector) return 0;
            if (role == Role.Collector)
                return status == Status.Banned ? 200 : (CardPool.Rank(card) < 2 ? 0 : 120);
            if (role == Role.Hoarder)
                return (!string.IsNullOrEmpty(favorite) && card.Type == favorite) ? 100 : 0;
            if (role == Role.Fighter && status == Status.Hot) return 100+StrengthBonus;
            if (role == Role.Fan && !string.IsNullOrEmpty(favorite) &&
                (card.Name.Contains(favorite) || card.DisplayName.Contains(favorite))) return 100+FanBonus;
            return 100;
        }

        public static long Quote(long value, int percent) =>
            Math.Min(int.MaxValue, (value * percent + 50) / 100);
    }

    [Serializable]
    internal sealed class Agenda
    {
        public int day;
        public Visit[] visits;
        public bool queued;
        public bool upperRoll;

        static readonly Role[] GuestRoles={Role.Citizen,Role.Fighter,Role.Fan,Role.Hoarder,Role.Duelist,Role.Bankrupt};
        public static Agenda Plan(int day, int seed, CardPool pool)
        {
            var rng = new Random(unchecked(seed ^ (day * 1000003)));
            var visits = new System.Collections.Generic.List<Visit>();
            decimal merchant=LocalizationManager.Rule(Role.Merchant).weekly_weight[(day-1)%7];
            if (merchant==1 || (decimal)rng.NextDouble()<merchant)
                visits.Add(Visit.Create(Role.Merchant,pool,rng));
            // One mutually exclusive guest slot. The collector replaces an eligible
            // buyer only when the native queue already contains an upper visitor.
            decimal roll=(decimal)rng.NextDouble();
            foreach (var role in GuestRoles)
            {
                roll-=LocalizationManager.Rule(role).daily_rate.Value;
                if(roll>=0) continue;
                visits.Add(Visit.Create(role,pool,rng));
                break;
            }
            bool upper=(decimal)rng.NextDouble()<LocalizationManager.Rule(Role.Collector).daily_rate.Value;
            return new Agenda { day=day, visits=visits.ToArray(), queued=false, upperRoll=upper };
        }
    }
}
