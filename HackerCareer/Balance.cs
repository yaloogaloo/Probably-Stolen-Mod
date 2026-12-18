using System;

namespace CyberwareManufacturer
{
    internal static class Balance
    {
        internal enum OutputGrade { Overlimit, Perfect, Standard, Low }

        internal const int InitialOutput = 50, StandardThreshold = 75, StandardOutput = 100, MaxCondition = 100;
        internal const int WorkUnitsPerPoint = 2;
        internal const int ArmBasePrice = 140, ChipPrice = 55, TerminalPrice = 220;
        internal const int PrintWork = 48, MetalCost = 1;

        internal static int Difficulty(int output) => output < StandardThreshold ? 100 :
            output < StandardOutput ? 150 : output == StandardOutput ? 200 : 300;

        internal static OutputGrade Grade(int output) => output > StandardOutput ? OutputGrade.Overlimit :
            output == StandardOutput ? OutputGrade.Perfect :
            output >= StandardThreshold ? OutputGrade.Standard : OutputGrade.Low;

        // A half-point of work preserves the exact speed of odd effective performance values.
        internal static long NightWork(int performance) => Math.Max(1, 50L * WorkUnitsPerPoint + performance);
        internal static int NightPower(int efficiency) => (int)Math.Max(1, (8 * (100L - Math.Min(85, efficiency)) + 99) / 100);

        internal static int UnlockResult(int output, int quality)
        {
            decimal rate = output;
            decimal budget = Math.Max(15, quality);
            Advance(StandardThreshold, 1);
            Advance(StandardOutput, 2);
            rate += budget / 10;
            return (int)Math.Min(int.MaxValue, Math.Ceiling(rate));

            void Advance(int boundary, int cost)
            {
                decimal gain = Math.Min(Math.Max(0, boundary - rate), budget / cost);
                rate += gain;
                budget -= gain * cost;
            }
        }

        internal static long ArmPrice(int output, int condition) => condition == 0 ? 8 :
            Math.Max(9, ArmBasePrice * ((long)InitialOutput + output) * condition / (150 * MaxCondition));

        internal static int RoundOldRate(int hundredths) => (int)((hundredths + 99L) / 100);
    }
}
