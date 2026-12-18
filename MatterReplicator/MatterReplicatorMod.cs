using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace MatterReplicator
{
    public class MatterReplicatorMod : IMod
    {
        public ModManifest Manifest { get; private set; }
        private ModLog _log;

        public void Init(ModManifest manifest)
        {
            Manifest = manifest;
            _log = new ModLog(manifest);
        }

        public void OnEnable()
        {
            ModHook.OnModItemDirectoryInit += OnModItemDirectoryInit;
            ModHook.OnCreateTooltipLate += MachineMatterReplicator.AppendMachineTooltip;

            _log?.Log("Enabled v0.1.11");
        }

        public void OnDisable()
        {
            ModHook.OnModItemDirectoryInit -= OnModItemDirectoryInit;
            ModHook.OnCreateTooltipLate -= MachineMatterReplicator.AppendMachineTooltip;
        }

        private static void OnModItemDirectoryInit(ModItemDirectory dir)
        {
            if (dir == null)
            {
                return;
            }

            dir.Add(ReplicatorRules.MachineItemId, MachineMatterReplicator.CreateMachine);
            dir.Add(ReplicatorRules.ManualItemId, MachineMatterReplicator.CreateManualItem);
        }
    }

    /// <summary>
    /// Harmony Patch #1: Wine Aging Pause (Stasis Field).
    /// Purpose: Prevents finished wine from gaining nightly aging (+1 day, +3 unitValue) while placed inside
    /// the Matter Replicator's input template slot or 5x5 output inventory.
    /// Scope: Only triggers when WineHelper.OnAgeWine(GameItem) is called during PlayerStore.EndNight().
    /// Why native ModHook is insufficient: ModHook provides OnGoingSleepEarly/Late around the entire night
    /// cycle, whereas WineHelper.OnAgeWine is invoked directly per wine bottle inside EndNight's item loop.
    /// </summary>
    [HarmonyPatch(typeof(WineHelper), nameof(WineHelper.OnAgeWine))]
    internal static class WineAgingPausePatch
    {
        [HarmonyPrefix]
        private static bool Prefix(GameItem item)
        {
            if (item == null)
            {
                return true;
            }

            if (IsInsideMatterReplicator(item))
            {
                // Pause aging while inside Matter Replicator input or output inventory
                return false;
            }

            return true;
        }

        private static bool IsInsideMatterReplicator(GameItem item)
        {
            GameItem parentMachine = GraphUtils.FindParentType<GameItem>(
                item,
                candidate => candidate != null && candidate.IsTag(ReplicatorRules.TagReplicatorMachine),
                null);

            return parentMachine != null;
        }
    }

    /// <summary>
    /// Harmony Patch #2: Hypertech Smuggler Stock Pool Integration.
    /// Purpose: Integrates the Matter Replicator as an equal-weight candidate inside the vanilla
    /// Hypertech Smuggler's random 5-item selection loop (instead of forcing an extra 6th item).
    /// Scope: Only executes when StoreClientListSupplier.CreateHypertechSmuggler() finishes its greeting
    /// dialogue and stocks the front counter table.
    /// Why native ModHook is insufficient: StoreClientListSupplier.HYPERTECH_SMUGGLER_STOCK is a private
    /// static readonly array with no ModHelper registration API (unlike loot tables).
    /// </summary>
    [HarmonyPatch(typeof(StoreClientListSupplier), nameof(StoreClientListSupplier.CreateHypertechSmuggler))]
    internal static class HypertechSmugglerStockPatch
    {
        private static readonly string[] FallbackVanillaStock = new string[]
        {
            "hypertech_electronic",
            "energy_credit_hyp",
            "turbo_booster_hypertech",
            "hypertech_bay",
            "mind_reprogrammer",
            "system_uncapped_neural_core"
        };

        private static readonly HashSet<string> FallbackOnePerVisit = new HashSet<string>(StringComparer.Ordinal)
        {
            "hypertech_bay",
            "system_uncapped_neural_core",
            "mind_reprogrammer"
        };

        [HarmonyPostfix]
        private static void Postfix(ref StoreClient __result)
        {
            if (__result == null || __result.mainDialogue == null)
            {
                return;
            }

            // Walk to the final dialogue node where vanilla attaches the stock-spawning endAction
            Dialogue tail = __result.mainDialogue;
            int safety = 0;
            while (tail.nextDialogue != null && safety < 32)
            {
                tail = tail.nextDialogue;
                safety++;
            }

            Action vanillaEndAction = tail.endAction;
            tail.SetEndAction(() =>
            {
                StockHypertechSmugglerWithPool(vanillaEndAction);
            });
        }

        private static void StockHypertechSmugglerWithPool(Action vanillaEndAction)
        {
            PlayerStore store = PlayerStore.Instance;
            if (store == null)
            {
                vanillaEndAction?.Invoke();
                return;
            }

            // Enforce vanilla Hypertech Smuggler unlock gate before including Matter Replicator in the pool
            bool smugglerUpgradeUnlocked = ModHelper.IsNetworkUpgradeUnlocked("HYPERTECH_SMUGGLER");
            StoreService smugglerService = StoreService.GetHypertechSmugglerService();
            bool smugglerServiceUnlocked = smugglerService != null && smugglerService.unlocked;

            if (!store.IsPropertyPaid && !smugglerUpgradeUnlocked && !smugglerServiceUnlocked)
            {
                vanillaEndAction?.Invoke();
                return;
            }

            string[] baseStock = AccessTools.Field(typeof(StoreClientListSupplier), "HYPERTECH_SMUGGLER_STOCK")
                ?.GetValue(null) as string[] ?? FallbackVanillaStock;
            HashSet<string> onePerVisit = AccessTools.Field(typeof(StoreClientListSupplier), "HYPERTECH_SMUGGLER_ONE_PER_VISIT")
                ?.GetValue(null) as HashSet<string> ?? FallbackOnePerVisit;
            object countObj = AccessTools.Field(typeof(StoreClientListSupplier), "HYPERTECH_SMUGGLER_STOCK_COUNT")
                ?.GetValue(null);
            int stockCount = countObj is int c && c > 0 ? c : 5;

            // Build equal-weight candidate pool: all vanilla hypertech items + matter_replicator
            List<string> pool = new List<string>(baseStock.Length + 1);
            for (int i = 0; i < baseStock.Length; i++)
            {
                if (!string.IsNullOrEmpty(baseStock[i]))
                {
                    pool.Add(baseStock[i]);
                }
            }
            if (!pool.Contains(ReplicatorRules.MachineItemId))
            {
                pool.Add(ReplicatorRules.MachineItemId);
            }

            // Execute the exact vanilla uniform random selection loop (stockCount = 5 items, no extra forced slot)
            for (int i = 0; i < stockCount && pool.Count > 0; i++)
            {
                int idx = RNG.GetRandomInt(0, pool.Count - 1);
                string chosen = pool[idx];

                if (string.Equals(chosen, ReplicatorRules.MachineItemId, StringComparison.Ordinal) ||
                    onePerVisit.Contains(chosen))
                {
                    pool.RemoveAt(idx);
                }

                store.AddDirectSellingItemToTable(
                    chosen,
                    isOwend: false,
                    isStolen: false,
                    ignorePerk: false,
                    forcedHeat: 0);
            }
        }
    }

    /// <summary>
    /// Harmony Patch #3: Hypertech Battery & Current Converter Host Isolation.
    /// Purpose: Vanilla HypertechBatteryHelper / CurrentConverterHelper scan all child inventories
    /// (GetHostMachine via parentInventory.GetParentItem(), FindHypertechBattery / FindConverter via FindAllChildItems()),
    /// which falsely treats an energy cell or converter placed in the Matter Replicator's input template slot or
    /// 5x5 output grid as the machine's active power source — breaking both Tooltip and Turbo Booster (CanBoostNow).
    /// Scope: Only restricts Matter Replicator (TagReplicatorMachine) so only MachineHelper.GetBatterySlot(machine)
    /// counts as its connected battery slot; all other machines and power-slot behavior remain 100% vanilla.
    /// </summary>
    [HarmonyPatch(typeof(HypertechBatteryHelper), nameof(HypertechBatteryHelper.GetHostMachine))]
    internal static class HypertechBatteryHostPatch
    {
        [HarmonyPostfix]
        private static void Postfix(GameItem __0, ref GameItem __result)
        {
            if (__result != null && __result.IsTag(ReplicatorRules.TagReplicatorMachine))
            {
                GameSlotInventory batterySlot = MachineHelper.GetBatterySlot(__result);
                if (batterySlot != null && !ReferenceEquals(__0?.parentInventory, batterySlot))
                {
                    __result = null;
                }
            }
        }
    }

    [HarmonyPatch(typeof(HypertechBatteryHelper), nameof(HypertechBatteryHelper.FindHypertechBattery))]
    internal static class HypertechBatteryFindPatch
    {
        [HarmonyPostfix]
        private static void Postfix(GameItem __0, ref GameItem __result)
        {
            if (__0 != null && __0.IsTag(ReplicatorRules.TagReplicatorMachine))
            {
                GameItem slotted = MachineHelper.GetBatterySlot(__0)?.childItem;
                __result = slotted != null && HypertechBatteryHelper.IsHypertechBattery(slotted) ? slotted : null;
            }
        }
    }

    [HarmonyPatch(typeof(CurrentConverterHelper), nameof(CurrentConverterHelper.GetHostMachine))]
    internal static class CurrentConverterHostPatch
    {
        [HarmonyPostfix]
        private static void Postfix(GameItem __0, ref GameItem __result)
        {
            if (__result != null && __result.IsTag(ReplicatorRules.TagReplicatorMachine))
            {
                GameSlotInventory batterySlot = MachineHelper.GetBatterySlot(__result);
                if (batterySlot != null && !ReferenceEquals(__0?.parentInventory, batterySlot))
                {
                    __result = null;
                }
            }
        }
    }

    [HarmonyPatch(typeof(CurrentConverterHelper), nameof(CurrentConverterHelper.FindConverter))]
    internal static class CurrentConverterFindPatch
    {
        [HarmonyPostfix]
        private static void Postfix(GameItem __0, ref GameItem __result)
        {
            if (__0 != null && __0.IsTag(ReplicatorRules.TagReplicatorMachine))
            {
                GameItem slotted = MachineHelper.GetBatterySlot(__0)?.childItem;
                __result = slotted != null && CurrentConverterHelper.IsCurrentConverter(slotted) ? slotted : null;
            }
        }
    }
}
