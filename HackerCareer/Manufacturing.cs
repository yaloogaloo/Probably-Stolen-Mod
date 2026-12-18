using System.Collections.Generic;
using HarmonyLib;
using static CyberwareManufacturer.Items;
using static CyberwareManufacturer.ModEntry;

namespace CyberwareManufacturer
{
    internal static class Manufacturing
    {
        private const string BatchOutput = Prefix + "print_output_percent";
        private const string OldBatchOutput = Prefix + "print_output_bp";
        private const string OldBatchGrade = Prefix + "print_batch_grade";

        internal static GameItem CreateChip()
        {
            var chip = Make(Chip, "chip", Balance.ChipPrice);
            chip.EnableTag(MachinePrinter.PRINTER_CHIP_TAG, false);
            MachineProgressHelper.SetSingleAdditionalRequiredItem(chip, "metal_ingot", Balance.MetalCost);
            MachineProgressHelper.InitProgressSourceItem(chip, Balance.PrintWork, Items.Arm, true, 1,
                MachinePrinter.PRINTER_METAL_PRINTING_TAG);
            return chip;
        }

        [HarmonyPatch(typeof(MachinePrinter), "CaptureIngotQuality")]
        private static class ReadConsumedMaterial
        {
            private static void Prefix(GameItem __0, GameItem __1, List<GameItem> __2)
            {
                if (!Enabled || __1?.identifier != Chip) return;
                var materials = MachineProgressHelper.GetItemsToConsume(__1, __2);
                if (materials.Count != 1) return;

                var ingot = materials[0];
                int output = IngotPurityHelper.GetPurity(ingot) switch
                {
                    IngotPurityHelper.INGOT_PURITY_PERFECT => 100,
                    IngotPurityHelper.INGOT_PURITY_VERY_HIGH => 75,
                    IngotPurityHelper.INGOT_PURITY_HIGH => 63,
                    _ => Balance.InitialOutput
                };
                Set(__0, BatchOutput, output);
                Log.Log($"Printer {__0.uniqueId} used ingot {ingot.uniqueId} ({IngotPurityHelper.GetPurity(ingot)}) for {output}% output.");
            }
        }

        [HarmonyPatch(typeof(MachinePrinter), nameof(MachinePrinter.HandlePrintedItemQuality))]
        private static class SetProductOutput
        {
            private static void Postfix(GameItem __0, GameItem __1)
            {
                if (!Enabled || !IsCyberware(__0)) return;
                int output = Get(__1, BatchOutput);
                if (output == 0)
                {
                    // Preserve a batch already paid for in 0.3.0 or 0.2.0.
                    output = Balance.RoundOldRate(Get(__1, OldBatchOutput));
                    if (output == 0) output = Get(__1, OldBatchGrade) switch
                    {
                        4 => 100,
                        3 => 75,
                        2 => 63,
                        _ => Balance.InitialOutput
                    };
                }
                RemoveTag(__1, BatchOutput);
                RemoveTag(__1, OldBatchOutput);
                RemoveTag(__1, OldBatchGrade);
                SetRate(__0, output);
                Log.Log($"Printer {__1.uniqueId} completed arm {__0.uniqueId}, output={Rate(__0)}%.");
            }
        }
    }
}
