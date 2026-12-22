using System;
using System.Linq;

namespace DeepSpaceYGO
{
    internal enum Role { Citizen, Fighter, Fan, Collector, Merchant, Duelist, Bankrupt, Specialist }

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

        public static string Title(Role role) => role switch
        {
            Role.Citizen => "刚入坑的萌新",
            Role.Fighter => "卡牌战力党",
            Role.Fan => "卡牌情怀党",
            Role.Collector => "上层区卡牌收集党",
            Role.Merchant => "卡牌商人",
            Role.Bankrupt => "破产的牌佬",
            Role.Specialist => "卡牌专收客",
            _ => "决斗者卖家"
        };

        internal static readonly string[] CardCategories =
            { "通常", "效果", "仪式", "融合", "同调", "超量", "灵摆", "连接", "魔法", "陷阱" };

        internal static string FormatCategoryFull(string category)
        {
            if (string.IsNullOrEmpty(category)) return "效果怪兽";
            return (category == "魔法" || category == "陷阱") ? category : category + "怪兽";
        }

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
                        // Formal duelist-seller rarity weights (ppm of 10000):
                        // 平卡42% 银字34% 面闪16% 金闪4.8% 浮雕2% 银碎0.95% 红碎0.23% 金碎0.02%
                        int grade = r < 4200 ? 0 : r < 7600 ? 1 : r < 9200 ? 2 :
                            r < 9680 ? 3 : r < 9880 ? 4 : r < 9975 ? 5 : r < 9998 ? 6 : 7;
                        return Market.Prefix + pool.DrawGrade(grade, rng).Id;
                    }).ToArray();
                    break;
                case Role.Collector: v.budget = rng.Next(2000, 4501); break;
                case Role.Citizen: v.budget = rng.Next(150, 501); break;
                case Role.Specialist:
                    v.budget = rng.Next(600, 1801);
                    v.favorite = CardCategories[rng.Next(CardCategories.Length)];
                    break;
                default:
                    v.budget = rng.Next(500, 1501);
                    if (role == Role.Fan)
                    {
                        // Fan favorites: any rarity; Rank>=1 is 银字+.
                        var names=pool.Cards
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
            // Strip common YGO print suffixes so fans match the base card name.
            foreach(var suffix in new[]{"·异画","·插画","(异画)","(插画)"})
                if(name.EndsWith(suffix,StringComparison.Ordinal)) name=name.Substring(0,name.Length-suffix.Length);
            return name.Split(' ','·')[0];
        }

        // 0 means refused. Percentages affect the live offer only.
        internal const int FanBonus = 900, StrengthBonus = 40, SpecialistBonus = 25;
        public int OfferPercent(Card card, Status status)
        {
            if (Seller) return 0;
            if (card == null) return (role == Role.Collector || role == Role.Specialist) ? 0 : 100;
            if (role == Role.Bankrupt) return 0;
            if (status == Status.Banned && role != Role.Collector) return 0;
            if (role == Role.Collector)
                return status == Status.Banned ? 200 : (CardPool.Rank(card) < 2 ? 0 : 120);
            if (role == Role.Specialist)
                return !string.IsNullOrEmpty(favorite) && string.Equals(card.Category, favorite, StringComparison.Ordinal)
                    ? 100 + SpecialistBonus : 0;
            if (role == Role.Fighter && status == Status.Hot) return 100+StrengthBonus;
            if (role == Role.Fan && !string.IsNullOrEmpty(favorite) && card.Name.Contains(favorite)) return 100+FanBonus;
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

        public static Agenda Plan(int day, int seed, CardPool pool)
        {
            var rng = new Random(unchecked(seed ^ (day * 1000003)));
            var visits = new System.Collections.Generic.List<Visit>();
            if ((day - 1) % 7 == 0 || rng.Next(100) < 25)
                visits.Add(Visit.Create(Role.Merchant, pool, rng));
            int roll = rng.Next(100);
            if (roll < 75) // 75% 总概率：买家、散卡卖家与以物换物合并池，内部随机分配
            {
                int r = rng.Next(100);
                Role picked = r < 16 ? Role.Citizen
                            : r < 31 ? Role.Fighter
                            : r < 46 ? Role.Fan
                            : r < 62 ? Role.Specialist
                            : r < 75 ? Role.Duelist
                            : r < 89 ? Role.Collector
                            : Role.Bankrupt;
                visits.Add(Visit.Create(picked, pool, rng));
            }
            return new Agenda { day=day, visits=visits.ToArray(), queued=false, upperRoll=rng.Next(4)==0 };
        }
    }
}
