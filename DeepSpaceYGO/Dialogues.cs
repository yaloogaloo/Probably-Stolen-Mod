using System;
using UnityEngine;

namespace DeepSpaceYGO
{
    [Serializable]
    internal sealed class DialogueBook
    {
        public string merchant_greeting = "今天到了一批新卡，爆金率很高哦，要买吗？";
        public string duelist_greeting = "我刚…呃，捡了几张决斗卡，想看看吗？";
        public string bankrupt_greeting = "求求你，给我一张银字卡吧，我这里拿东西跟你换。";
        public string buyer_prefix = "老板，有什么好卡卖吗，我预算是 {budget}。";
        public string buyer_citizen = "老板，我有{budget}，你这里都有什么卡啊，拿出来看一看。";
        public string buyer_fighter = "我预算是 {budget}。有什么好卡吗？如果是冠军卡我愿意多加钱哦";
        public string buyer_fan = "你这里有「{favorite}」的卡吗？只要是这个系列，我愿意出六倍价钱。其他卡也可以看看，我预算是 {budget}。";
        public string kaiba_pay = "我带来了{amount}信用点，有我要的卡的话就全给你了。";
        public string kaiba_monster = "有没有{atk}攻以上的效果或者通常怪兽，而且起码要面闪以上。";
        public string kaiba_spell = "魔法卡也给我来{count}张。";
        public string kaiba_trap = "陷阱卡也给我来{count}张。";
        public string kaiba_fail = "连这都没有，搞什么啊？";
        public string buyer_collector = "我只收集银字及以上的稀有卡，如果你这里有禁卡我也愿意高价收。";
        public string buyer_yugi = "我有{budget}，你这里都有什么卡，如果是黑魔导系列我愿意加钱。";
        public string yugi_normal = "这张可以。普通卡按市价收。";
        public string yugi_dark_magician = "黑魔导系列的卡，我愿意多出四成价钱。";
        public string yugi_banned = "禁卡我不能收。";
        public string yugi_noncard = "我只收游戏王单卡。卡包和其他东西就不必了。";
        public string yugi_deal = "成交。";
        public string yugi_bye = "今天就到这里，多谢。";
        public string buyer_specialist = "我有{budget}预算，我只买{category}卡";
        public string weekly_merchant_here = "商人的货舱已到港，今天进店可无限补货。";
        public string weekly_merchant_away = "今日没有卡包专船靠港。卡牌商人每周一固定到店，其余日子另有一至两天到港。";

        public string mentor_ygo_1 = "最近这个叫游戏王的卡牌游戏在空间站火了，也不懂为什么这些纸做的小卡片能卖那么多钱。";
        public string mentor_ygo_2 = "但是这是门好生意，这个卡册、导师笔记和幸运卡片送给你。卡册可以把卡牌都放进去，幸运卡片能帮你一次拆开多包。";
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
                if (!string.IsNullOrWhiteSpace(parsed.buyer_citizen)) book.buyer_citizen = parsed.buyer_citizen;
                if (!string.IsNullOrWhiteSpace(parsed.buyer_fighter)) book.buyer_fighter = parsed.buyer_fighter;
                if (!string.IsNullOrWhiteSpace(parsed.buyer_fan)) book.buyer_fan = parsed.buyer_fan;
                if (!string.IsNullOrWhiteSpace(parsed.kaiba_pay)) book.kaiba_pay = parsed.kaiba_pay;
                if (!string.IsNullOrWhiteSpace(parsed.kaiba_monster)) book.kaiba_monster = parsed.kaiba_monster;
                if (!string.IsNullOrWhiteSpace(parsed.kaiba_spell)) book.kaiba_spell = parsed.kaiba_spell;
                if (!string.IsNullOrWhiteSpace(parsed.kaiba_trap)) book.kaiba_trap = parsed.kaiba_trap;
                if (!string.IsNullOrWhiteSpace(parsed.kaiba_fail)) book.kaiba_fail = parsed.kaiba_fail;
                if (!string.IsNullOrWhiteSpace(parsed.buyer_collector)) book.buyer_collector = parsed.buyer_collector;
                if (!string.IsNullOrWhiteSpace(parsed.buyer_yugi)) book.buyer_yugi = parsed.buyer_yugi;
                if (!string.IsNullOrWhiteSpace(parsed.yugi_normal)) book.yugi_normal = parsed.yugi_normal;
                if (!string.IsNullOrWhiteSpace(parsed.yugi_dark_magician)) book.yugi_dark_magician = parsed.yugi_dark_magician;
                if (!string.IsNullOrWhiteSpace(parsed.yugi_banned)) book.yugi_banned = parsed.yugi_banned;
                if (!string.IsNullOrWhiteSpace(parsed.yugi_noncard)) book.yugi_noncard = parsed.yugi_noncard;
                if (!string.IsNullOrWhiteSpace(parsed.yugi_deal)) book.yugi_deal = parsed.yugi_deal;
                if (!string.IsNullOrWhiteSpace(parsed.yugi_bye)) book.yugi_bye = parsed.yugi_bye;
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
            if(role==Role.Citizen) return buyer_citizen.Replace("{budget}",budget.ToString());
            if(role==Role.Yugi) return buyer_yugi.Replace("{budget}",budget.ToString());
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

        public string FormatKaibaPay(int amount) => kaiba_pay.Replace("{amount}", amount.ToString());
        public string FormatKaibaMonster(int atk) => kaiba_monster.Replace("{atk}", atk.ToString());
        public string FormatKaibaExtra(string extraType, int count) =>
            (extraType == "陷阱" ? kaiba_trap : kaiba_spell).Replace("{count}", count.ToString());
    }
}
