using System;

namespace DeepSpaceYGO
{
    /// <summary>
    /// Lucky-card cumulative open milestones. Pure functions and save-state only;
    /// rank/print tables stay in CardPool and PrintIssue.
    /// </summary>
    internal static class LuckyMilestone
    {
        public const int RareRankMin = 2;
        public const int RareRankMax = 7;

        public static int TrailingZeros(int opened)
        {
            if (opened <= 0) return 0;
            int zeros = 0;
            int n = opened;
            while (n % 10 == 0)
            {
                zeros++;
                n /= 10;
                if (zeros >= 10) break;
            }
            return zeros;
        }

        /// <summary>0 none, 1 first, 2 second, 3 third. Highest matching tier only.</summary>
        public static int Tier(int opened)
        {
            int zeros = TrailingZeros(opened);
            if (zeros >= 4) return 3;
            if (zeros == 3) return 2;
            if (zeros == 2) return 1;
            return 0;
        }

        public static float WeightMult(int tier) => tier switch
        {
            1 => 1.25f,
            2 => 1.50f,
            3 => 1.75f,
            _ => 1f
        };

        public static float BoostPrintChance(float baseChance, float mult)
        {
            if (baseChance <= 0f) return 0f;
            if (mult <= 1f) return Math.Max(0f, Math.Min(1f, baseChance));
            double boosted = (double)baseChance * mult;
            if (boosted < 0d) return 0f;
            if (boosted > 1d) return 1f;
            return (float)boosted;
        }

        /// <summary>
        /// Multiply ranks 2..7, then renormalize to <paramref name="scale"/>.
        /// Rank 0/1 stay in the same pool; slots.csv itself is not modified.
        /// </summary>
        public static int[] AdjustRankWeights(int[] baseWeights, float rareMult, int scale)
        {
            if (baseWeights == null) throw new ArgumentNullException(nameof(baseWeights));
            if (scale <= 0) throw new ArgumentOutOfRangeException(nameof(scale));
            var adjusted = new int[baseWeights.Length];
            if (rareMult <= 1f)
            {
                Array.Copy(baseWeights, adjusted, baseWeights.Length);
                return adjusted;
            }

            var raw = new double[baseWeights.Length];
            double sum = 0d;
            for (int i = 0; i < baseWeights.Length; i++)
            {
                double w = Math.Max(0, baseWeights[i]);
                if (i >= RareRankMin && i <= RareRankMax) w *= rareMult;
                raw[i] = w;
                sum += w;
            }
            if (sum <= 0d)
            {
                Array.Copy(baseWeights, adjusted, baseWeights.Length);
                return adjusted;
            }

            var frac = new double[baseWeights.Length];
            int assigned = 0;
            for (int i = 0; i < raw.Length; i++)
            {
                double exact = raw[i] * scale / sum;
                int floor = (int)Math.Floor(exact);
                if (floor < 0) floor = 0;
                adjusted[i] = floor;
                frac[i] = exact - floor;
                assigned += floor;
            }
            int remain = scale - assigned;
            while (remain > 0)
            {
                int best = 0;
                for (int i = 1; i < frac.Length; i++)
                    if (frac[i] > frac[best]) best = i;
                adjusted[best]++;
                frac[best] = -1d;
                remain--;
            }
            return adjusted;
        }
    }

    internal sealed class LuckyRewardState
    {
        public int Opened;
        public int PendingTier;
        public int PendingFrom;
        public int Consumed = 1;
        public int Session;

        public int ActiveTier => Consumed == 0 && PendingTier > 0 ? PendingTier : 0;

        public float ActiveMult => LuckyMilestone.WeightMult(ActiveTier);

        public static LuckyRewardState FromSave(int opened, int pendingTier, int pendingFrom, int consumed, int session)
        {
            return new LuckyRewardState
            {
                Opened = Math.Max(0, opened),
                PendingTier = pendingTier < 0 ? 0 : pendingTier,
                PendingFrom = Math.Max(0, pendingFrom),
                Consumed = consumed,
                Session = Math.Max(0, session)
            };
        }

        public void ConsumeAfterDraw()
        {
            if (ActiveTier == 0) return;
            Consumed = 1;
            PendingTier = 0;
        }

        public void AfterSuccessfulLuckyPack()
        {
            if (Opened < int.MaxValue) Opened++;
            int tier = LuckyMilestone.Tier(Opened);
            if (tier <= 0) return;
            PendingTier = tier;
            PendingFrom = Opened;
            Consumed = 0;
            if (Session < int.MaxValue) Session++;
        }
    }
}
