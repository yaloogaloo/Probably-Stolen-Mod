using System;
using System.Collections.Generic;
using System.Linq;

namespace DeepSpaceYGO
{
    internal static class KaibaOrder
    {
        internal static readonly int[] AttackChoices = { 2000, 2500, 3000 };

        internal static bool IsNormalOrEffect(Card card) =>
            card != null && (card.Category == "通常" || card.Category == "效果");

        internal static bool QualifiesMonster(Card card, Visit order) =>
            order != null && IsNormalOrEffect(card) &&
            CardPool.Rank(card) >= Math.Max(2, order.minRank) &&
            card.Attack >= order.atkNeed && order.atkNeed > 0;

        internal static bool QualifiesExtra(Card card, Visit order) =>
            order != null && !string.IsNullOrEmpty(order.extraType) &&
            card != null && string.Equals(card.Category, order.extraType, StringComparison.Ordinal);

        internal static bool NeedsExtra(Visit order) =>
            order != null && !string.IsNullOrEmpty(order.extraType) && order.extraCount > 0;

        internal static List<T> Select<T>(IEnumerable<T> items, Func<T, Card> resolve, Visit order)
        {
            var chosen = new List<T>();
            if (items == null || order == null || order.orderDone) return chosen;
            bool monster = false;
            int extra = 0;
            foreach (var item in items)
            {
                var card = resolve(item);
                if (!monster && QualifiesMonster(card, order))
                {
                    chosen.Add(item);
                    monster = true;
                    continue;
                }
                if (NeedsExtra(order) && extra < order.extraCount && QualifiesExtra(card, order))
                {
                    chosen.Add(item);
                    extra++;
                }
            }
            return chosen;
        }

        internal static bool Satisfied(IEnumerable<Card> cards, Visit order)
        {
            if (order == null || order.orderDone) return false;
            var selected = Select(cards ?? Array.Empty<Card>(), c => c, order);
            int monsters = selected.Count(c => QualifiesMonster(c, order));
            int extras = selected.Count(c => QualifiesExtra(c, order));
            return monsters == 1 && (!NeedsExtra(order) || extras == order.extraCount);
        }

        internal static string StatusText(Visit order, IEnumerable<Card> table)
        {
            if (order == null) return "";
            var cards = (table ?? Array.Empty<Card>()).Where(c => c != null).ToArray();
            bool ready = Satisfied(cards, order);
            string extra = NeedsExtra(order)
                ? $"，另需{order.extraType} {order.extraCount} 张"
                : "，无附加卡";
            return $"固定收购 {order.budget} 信用点；通常/效果怪兽，ATK≥{order.atkNeed}，面闪及以上{extra}。当前条件{(ready ? "已满足" : "未满足")}。";
        }
    }
}
