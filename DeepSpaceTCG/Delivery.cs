using System;
using System.Collections.Generic;

namespace DeepSpaceTCG
{
    internal static class Delivery
    {
        // Every created item is staged before placement, including the failed one.
        internal static bool TryPack<T>(Card[] draw, Func<Card, List<T>, bool> place,
            Func<bool> consume, Action<T> destroy)
        {
            if (draw == null || draw.Length == 0) return false;
            var staged = new List<T>(draw.Length);
            bool committed = false;
            try
            {
                foreach (Card card in draw)
                    if (!place(card, staged)) return false;
                committed = staged.Count == draw.Length && consume();
                return committed;
            }
            finally
            {
                if (!committed) foreach (var item in staged) destroy(item);
            }
        }
    }
}
