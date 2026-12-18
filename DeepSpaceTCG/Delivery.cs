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
            if (draw.Length != 5) throw new ArgumentException("Expected five cards");
            var staged = new List<T>(5);
            bool committed = false;
            try
            {
                foreach (Card card in draw)
                    if (!place(card, staged)) return false;
                committed = staged.Count == 5 && consume();
                return committed;
            }
            finally
            {
                if (!committed) foreach (var item in staged) destroy(item);
            }
        }
    }
}
