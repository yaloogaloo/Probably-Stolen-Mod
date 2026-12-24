using System;
using System.Linq;

namespace DeepSpaceYGO
{
    internal enum Role { Citizen, Fighter, Fan, Collector, Merchant, Duelist, Bankrupt, Specialist, Kaiba, Yugi }

    [Serializable]
    internal sealed class Visit
    {
        public Role role;
        public int budget;
        public string favorite;
        public string[] stock;
        public int atkNeed;
        public int minRank;
        public string extraType;
        public int extraCount;
        public bool orderDone;
        public string orderId;
        public string Name => Title(role);
        public string DisplayName(string template) => Name;
        public bool Seller => role == Role.Merchant || role == Role.Duelist;
        public bool Guest => role != Role.Merchant;

        public static string Title(Role role) => role switch
        {
            Role.Citizen => "九十九游马",
            Role.Fighter => "卡牌战力党",
            Role.Fan => "卡牌情怀党",
            Role.Collector => "上层区卡牌收集党",
            Role.Merchant => "卡牌商人",
            Role.Bankrupt => "破产的牌佬",
            Role.Specialist => "卡牌专收客",
            Role.Kaiba => "海马濑人",
            Role.Yugi => "武藤游戏",
            _ => "决斗者卖家"
        };

        internal static readonly string[] CardCategories =
            { "通常", "效果", "仪式", "融合", "同调", "超量", "灵摆", "连接", "魔法", "陷阱" };

        // Regular counter guests. Kaiba is scheduled separately as an upper-area visitor.
        internal static readonly Role[] GuestPool =
            { Role.Duelist, Role.Citizen, Role.Fan, Role.Collector, Role.Bankrupt, Role.Yugi };
        internal static readonly Role[] UpperGuestPool = { Role.Kaiba };
        internal static int GuestSlotCount => GuestPool.Length + UpperGuestPool.Length;
        internal const string DarkMagicianSeries = "dark_magician";
        internal const int YugiBonus = 40;
        // Guest-visit weights sum to 1000. Yugi is 12%; the previous six guests keep equal shares of the remaining 88%.
        internal static readonly (Role role, int weight)[] GuestWeights =
        {
            (Role.Duelist, 147), (Role.Citizen, 147), (Role.Fan, 147), (Role.Collector, 147),
            (Role.Bankrupt, 146), (Role.Kaiba, 146), (Role.Yugi, 120)
        };
        internal static int GuestWeightTotal => GuestWeights.Sum(p => p.weight);
        internal static Role PickGuest(Random rng)
        {
            int roll = rng.Next(GuestWeightTotal);
            foreach (var pair in GuestWeights)
            {
                roll -= pair.weight;
                if (roll < 0) return pair.role;
            }
            return Role.Yugi;
        }
        internal static bool AllowsBannedCards(Role role) => role == Role.Collector;

        internal static string FormatCategoryFull(string category)
        {
            if (string.IsNullOrEmpty(category)) return "效果怪兽";
            return (category == "魔法" || category == "陷阱") ? category : category + "怪兽";
        }

        public static Visit Create(Role role, CardPool pool, Random rng, ArchetypeCatalog catalog = null)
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
                        // Formal duelist-seller rarity weights (ppm of 10000):
                        // 平卡42% 银字34% 面闪16% 金闪4.8% 浮雕2% 银碎0.95% 红碎0.23% 金碎0.02%
                        int grade = r < 4200 ? 0 : r < 7600 ? 1 : r < 9200 ? 2 :
                            r < 9680 ? 3 : r < 9880 ? 4 : r < 9975 ? 5 : r < 9998 ? 6 : 7;
                        return Market.Prefix + pool.DrawGrade(grade, rng).Id;
                    }).ToArray();
                    break;
                case Role.Collector: v.budget = rng.Next(2000, 4501); break;
                case Role.Yugi: v.budget = rng.Next(500, 1501); break;
                case Role.Citizen: v.budget = rng.Next(150, 501); break;
                case Role.Kaiba:
                    v.budget = rng.Next(1200, 3001);
                    v.atkNeed = new[] { 2000, 2500, 3000 }[rng.Next(3)];
                    v.minRank = 2;
                    v.orderId = "kaiba-" + rng.Next(int.MaxValue).ToString("X8");
                    if (rng.Next(2) == 0)
                    {
                        v.extraType = rng.Next(2) == 0 ? "魔法" : "陷阱";
                        v.extraCount = rng.Next(1, 6);
                    }
                    break;
                case Role.Specialist:
                    v.budget = rng.Next(600, 1801);
                    v.favorite = CardCategories[rng.Next(CardCategories.Length)];
                    break;
                default:
                    v.budget = rng.Next(500, 1501);
                    if (role == Role.Fan)
                    {
                        var ids = ValidSeries(catalog);
                        if (ids.Length > 0) v.favorite = ids[rng.Next(ids.Length)];
                    }
                    break;
            }
            return v;
        }

        internal static string[] ValidSeries(ArchetypeCatalog catalog) =>
            catalog?.OfficialIds() ?? Array.Empty<string>();

        internal static string Family(string name)
        {
            if(string.IsNullOrWhiteSpace(name)) return "";
            name=name.Trim();
            foreach(var suffix in new[]{"·异画","·插画","(异画)","(插画)"})
                if(name.EndsWith(suffix,StringComparison.Ordinal)) name=name.Substring(0,name.Length-suffix.Length);
            return name.Split(' ','·')[0];
        }

        // 0 means refused. Percentages affect the live offer only.
        internal const int FanBonus = 500, StrengthBonus = 40, SpecialistBonus = 25;
        public int OfferPercent(Card card, Status status, ArchetypeCatalog catalog = null)
        {
            if (Seller || role == Role.Kaiba) return 0;
            if (card == null) return (role == Role.Collector || role == Role.Specialist || role == Role.Yugi) ? 0 : 100;
            if (role == Role.Bankrupt) return 0;
            if (status == Status.Banned && !AllowsBannedCards(role)) return 0;
            if (role == Role.Collector)
                return status == Status.Banned ? 200 : (CardPool.Rank(card) < 2 ? 0 : 120);
            if (role == Role.Yugi)
                return catalog != null && catalog.Belongs(card.Id, DarkMagicianSeries) ? 100 + YugiBonus : 100;
            if (role == Role.Specialist)
                return !string.IsNullOrEmpty(favorite) && string.Equals(card.Category, favorite, StringComparison.Ordinal)
                    ? 100 + SpecialistBonus : 0;
            if (role == Role.Fighter && status == Status.Hot) return 100+StrengthBonus;
            if (role == Role.Fan && catalog != null && catalog.Belongs(card.Id, favorite)) return 100+FanBonus;
            return 100;
        }

        public static long Quote(long value, int percent) =>
            Math.Min(int.MaxValue, (value * percent + 50) / 100);

        internal Visit RepairLegacy(CardPool pool, ArchetypeCatalog catalog, Random rng)
        {
            if (role == Role.Fighter || role == Role.Specialist)
            {
                var fan = Create(Role.Fan, pool, rng, catalog);
                if (budget >= 500 && budget <= 1500) fan.budget = budget;
                return fan;
            }
            if (role == Role.Fan && (catalog == null || !catalog.IsOfficial(favorite)))
            {
                var ids = ValidSeries(catalog);
                if (ids.Length > 0) favorite = ids[rng.Next(ids.Length)];
            }
            if (role == Role.Kaiba)
            {
                if (budget < 1200 || budget > 3000) budget = rng.Next(1200, 3001);
                if (atkNeed != 2000 && atkNeed != 2500 && atkNeed != 3000)
                    atkNeed = new[] { 2000, 2500, 3000 }[rng.Next(3)];
                if (minRank < 2) minRank = 2;
                if (string.IsNullOrEmpty(orderId)) orderId = "kaiba-" + rng.Next(int.MaxValue).ToString("X8");
                if (!string.IsNullOrEmpty(extraType) && extraType != "魔法" && extraType != "陷阱")
                {
                    extraType = null;
                    extraCount = 0;
                }
                if (string.IsNullOrEmpty(extraType)) extraCount = 0;
                else if (extraCount < 1 || extraCount > 5) extraCount = rng.Next(1, 6);
            }
            return this;
        }
    }

    [Serializable]
    internal sealed class Agenda
    {
        public int day;
        public Visit[] visits;
        public bool queued;
        public bool upperRoll;

        public static int[] PlanMerchantDays(int week, int seed)
        {
            var rng = new Random(unchecked(seed ^ (week * 917611) ^ 0x4D455243));
            var days = new System.Collections.Generic.List<int> { 0 };
            int extra = rng.Next(1, 3);
            var rest = new System.Collections.Generic.List<int> { 1, 2, 3, 4, 5, 6 };
            for (int i = 0; i < extra; i++)
            {
                int idx = rng.Next(rest.Count);
                days.Add(rest[idx]);
                rest.RemoveAt(idx);
            }
            days.Sort();
            return days.ToArray();
        }

        public static Agenda Plan(int day, int seed, CardPool pool, ArchetypeCatalog catalog = null, int[] merchantDays = null)
        {
            var rng = new Random(unchecked(seed ^ (day * 1000003)));
            var visits = new System.Collections.Generic.List<Visit>();
            int weekday = (day - 1) % 7;
            merchantDays ??= PlanMerchantDays(1 + (day - 1) / 7, seed);
            if (Array.IndexOf(merchantDays, weekday) >= 0)
                visits.Add(Visit.Create(Role.Merchant, pool, rng, catalog));
            if (rng.Next(100) < 75)
            {
                visits.Add(Visit.Create(Visit.PickGuest(rng), pool, rng, catalog));
            }
            return new Agenda { day=day, visits=visits.ToArray(), queued=false, upperRoll=rng.Next(4)==0 };
        }

        internal void RepairLegacy(CardPool pool, ArchetypeCatalog catalog, int seed)
        {
            if (visits == null) { visits = Array.Empty<Visit>(); return; }
            var rng = new Random(unchecked(seed ^ (day * 1000003) ^ 0x51A9));
            for (int i = 0; i < visits.Length; i++)
                if (visits[i] != null) visits[i] = visits[i].RepairLegacy(pool, catalog, rng);
        }
    }
}
