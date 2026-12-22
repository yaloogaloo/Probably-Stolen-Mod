using System;
using UnityEngine;

namespace DeepSpaceYGO
{
    [Serializable]
    internal sealed class DialogueBook
    {
        public string merchant_greeting = "今天到了一批新卡，爆金率很高哦，要买吗？";
        public string duelist_greeting = "我刚偷...呃，捡了几张卡，想看看吗？";
        public string bankrupt_greeting = "求求你，给我一张银字卡吧，我这里拿东西跟你换。";
        public string buyer_prefix = "老板，有什么好卡卖吗，我预算是 {budget}。";
        public string buyer_fighter = "我预算是 {budget}。有什么好卡吗？如果是冠军卡我愿意多加钱哦";
        public string buyer_fan = "你这里有「{favorite}」吗？只要是它的卡，我愿意加钱。其他卡也可以看看，我预算是 {budget}。";
        public string buyer_collector = "我只收集银字及以上的稀有卡，如果你这里有禁卡我也愿意高价收。";
        public string buyer_specialist = "我有{budget}预算，我只买{category}卡";
        public string weekly_merchant_here = "商人的货舱已到港，今天进店可无限补货。";
        public string weekly_merchant_away = "今日没有卡包专船靠港，周一固定补货。";

        public string mentor_ygo_1 = "最近这个叫游戏王的卡牌游戏在空间站火了，也不懂为什么这些纸做的小卡片能卖那么多钱。";
        public string mentor_ygo_2 = "但是这是门好生意，这个决斗者卡册送给你，你可以把卡牌都放进去。";
        public string mentor_ygo_3 = "提醒你一下，你别和他们一样，也把赚来的钱都买卡牌了。";
        public static DialogueBook Load(string json)
        {
            var book = new DialogueBook();
            if (string.IsNullOrWhiteSpace(json)) return book;
            try
            {
                var parsed = JsonUtility.FromJson<DialogueBook>(json);
                if (parsed == null) return book;
                if (!string.IsNullOrWhiteSpace(parsed.mentor_ygo_3)) book.mentor_ygo_3 = parsed.mentor_ygo_3;
                if (!string.IsNullOrWhiteSpace(parsed.mentor_ygo_2)) book.mentor_ygo_2 = parsed.mentor_ygo_2;
                if (!string.IsNullOrWhiteSpace(parsed.mentor_ygo_1)) book.mentor_ygo_1 = parsed.mentor_ygo_1;
                if (!string.IsNullOrWhiteSpace(parsed.merchant_greeting)) book.merchant_greeting = parsed.merchant_greeting;
                if (!string.IsNullOrWhiteSpace(parsed.duelist_greeting)) book.duelist_greeting = parsed.duelist_greeting;
                if (!string.IsNullOrWhiteSpace(parsed.bankrupt_greeting)) book.bankrupt_greeting = parsed.bankrupt_greeting;
                if (!string.IsNullOrWhiteSpace(parsed.buyer_prefix)) book.buyer_prefix = parsed.buyer_prefix;
                if (!string.IsNullOrWhiteSpace(parsed.buyer_fighter)) book.buyer_fighter = parsed.buyer_fighter;
                if (!string.IsNullOrWhiteSpace(parsed.buyer_fan)) book.buyer_fan = parsed.buyer_fan;
                if (!string.IsNullOrWhiteSpace(parsed.buyer_collector)) book.buyer_collector = parsed.buyer_collector;
                if (!string.IsNullOrWhiteSpace(parsed.buyer_specialist)) book.buyer_specialist = parsed.buyer_specialist;
                if (!string.IsNullOrWhiteSpace(parsed.weekly_merchant_here)) book.weekly_merchant_here = parsed.weekly_merchant_here;
                if (!string.IsNullOrWhiteSpace(parsed.weekly_merchant_away)) book.weekly_merchant_away = parsed.weekly_merchant_away;
            }
            catch (Exception) { }
            return book;
        }

        public string FormatMerchant(int price) =>
            merchant_greeting.Replace("{price}", price.ToString());

        public string FormatBuyer(int budget, Role role, string favorite)
        {
            if(role==Role.Collector) return buyer_collector.Replace("{budget}",budget.ToString());
            if(role==Role.Specialist)
                return buyer_specialist
                    .Replace("{budget}", budget.ToString())
                    .Replace("{category}", Visit.FormatCategoryFull(favorite));
            string body = role switch
            {
                Role.Fighter => buyer_fighter,
                Role.Fan => buyer_fan.Replace("{favorite}", favorite ?? ""),
                _ => ""
            };
            // Legacy configurations may already include the budget in a complete greeting.
            return (body.Contains("{budget}") ? body : buyer_prefix + body).Replace("{budget}", budget.ToString());
        }
    }
}
