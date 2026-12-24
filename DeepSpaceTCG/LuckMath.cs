using System;

namespace DeepSpaceTCG
{
    internal static class LuckMath
    {
        public static double GradeK(string rarity) => rarity switch
        {
            "R" => 0.2d,
            "RR" => 0.4d,
            "AR" => 0.6d,
            "SR" => 0.8d,
            "SAR" => 1.0d,
            "UR" => 1.0d,
            _ => 0.0d
        };

        public static double[] ApplyWeights(double[] baseWeights, int luck)
        {
            int n = baseWeights?.Length ?? 0;
            var scaled = new double[n];
            if (n == 0) return scaled;
            double t = luck / 100.0d;
            double sum = 0d;
            for (int i = 0; i < n; i++)
            {
                double baseWeight = baseWeights[i] > 0d ? baseWeights[i] : 0d;
                string rarity = i < CardPool.Grades.Length ? CardPool.Grades[i] : "";
                double weight = baseWeight * (1d + GradeK(rarity) * t);
                if (weight < 0d) weight = 0d;
                scaled[i] = weight;
                sum += weight;
            }
            if (sum <= 0d) return scaled;
            for (int i = 0; i < n; i++) scaled[i] /= sum;
            return scaled;
        }
    }
}
