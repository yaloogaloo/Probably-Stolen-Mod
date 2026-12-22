using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace DeepSpaceTCG
{
    internal sealed class CommissionRule
    {
        public string id = "deep_space_tcg.commission.flat_to_token";
        public string mode = "any_cu";
        public bool enabled = true;
        public string titleKey = "Commission.flatTitle";
        public string descKey = "Commission.flatDesc";
        public string progressKey = "Commission.progress";
        public string requesterKey = "Commission.requester";
        public string[] rarities = { "C", "U" };
        public int requiredCount = 1000;
        public int lockedKeepCount = 2;
        public int rewardTokenCount = 1;
        public double dailyChance = 0.2;
        public int minDays = 3;
        public int maxDays = 3;

        public bool MatchesRarity(string rarity)
        {
            if (string.IsNullOrEmpty(rarity) || rarities == null) return false;
            for (int i = 0; i < rarities.Length; i++)
                if (string.Equals(rarities[i], rarity, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }
    }

    internal sealed class CommissionConfigFile
    {
        public double dailyChance = 0.2;
        public int minDays = 3;
        public int maxDays = 3;
        public List<CommissionRule> commissions = new List<CommissionRule>();
    }

    internal sealed class PremiumPackConfig
    {
        public string packId = Market.PremiumPack;
        public int cardsPerPack = 5;
        public int tokenCost = 1;
        public int referencePrice = 25000;
        public Dictionary<string, int> weights = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public int[] ResolveGradeWeights()
        {
            var arr = new int[CardPool.Grades.Length];
            int sum = 0;
            for (int i = 0; i < CardPool.Grades.Length; i++)
            {
                int w = 0;
                if (weights != null) weights.TryGetValue(CardPool.Grades[i], out w);
                if (w < 0) w = 0;
                arr[i] = w;
                sum += w;
            }
            if (sum <= 0)
                return new[] { 0, 0, 3600, 3000, 2000, 1000, 300, 100 };
            return arr;
        }
    }

    internal sealed class PremiumShopEntry
    {
        public string itemId = Market.PremiumPack;
        public int tokenCost = 1;
        public int quantity = 1;
        public string nameKey = "Entry.premiumPack";
    }

    internal sealed class PremiumShopConfig
    {
        public int tokenCreditValue = 5000;
        public int favorCost = 500;
        public int serviceCost = 500;
        public int serviceCooldown = 3;
        public int stockPerVisit = 5;
        public List<PremiumShopEntry> items = new List<PremiumShopEntry>();
    }

    internal static class PremiumConfigLoader
    {
        public static CommissionConfigFile LoadCommissionConfig(string modId)
        {
            var raw = ModHelper.ReadModFileText(modId, "Data/commissions.json");
            var cfg = string.IsNullOrWhiteSpace(raw) ? null : JsonConvert.DeserializeObject<CommissionConfigFile>(raw);
            if (cfg == null) cfg = new CommissionConfigFile();
            if (cfg.commissions == null || cfg.commissions.Count == 0)
                cfg.commissions = new List<CommissionRule> { new CommissionRule() };
            return cfg;
        }

        public static List<CommissionRule> LoadCommissions(string modId) => LoadCommissionConfig(modId).commissions;

        public static PremiumPackConfig LoadPremiumPack(string modId)
        {
            var raw = ModHelper.ReadModFileText(modId, "Data/premium_pack.json");
            var cfg = string.IsNullOrWhiteSpace(raw) ? null : JsonConvert.DeserializeObject<PremiumPackConfig>(raw);
            return cfg ?? new PremiumPackConfig();
        }

        public static PremiumShopConfig LoadPremiumShop(string modId)
        {
            var raw = ModHelper.ReadModFileText(modId, "Data/premium_shop.json");
            var cfg = string.IsNullOrWhiteSpace(raw) ? null : JsonConvert.DeserializeObject<PremiumShopConfig>(raw);
            if (cfg == null) cfg = new PremiumShopConfig();
            if (cfg.items == null || cfg.items.Count == 0) cfg.items = new List<PremiumShopEntry> { new PremiumShopEntry() };
            return cfg;
        }
    }
}
