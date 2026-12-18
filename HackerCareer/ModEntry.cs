using System;

namespace CyberwareManufacturer
{
    public sealed class ModEntry : IMod
    {
        // Preserve loader identity so the old and new careers cannot both be enabled.
        internal const string Id = "hacker_career";
        internal const string Prefix = "cyberware_manufacturer.";
        internal static ModLog Log;
        internal static bool Enabled;

        public void Init(ModManifest manifest) => Log = new ModLog(manifest);

        public void OnEnable()
        {
            if (Enabled) return;
            Enabled = true;
            if (!TypeHelper.ALL_TYPES_LIST.Contains(Items.CyberwareType)) TypeHelper.ALL_TYPES_LIST.Add(Items.CyberwareType);
            ModHook.OnModItemDirectoryInit += RegisterItems;
            ModHook.OnGameLoadedLate += Terminal.RestorePlacements;
            ModHook.OnGameLoadedLate += Labels.RestoreSavedLabels;
            ModHook.OnGameLoadedLate += CommissaryStock.Restore;
            ModHelper.AddStartingScenario(Id, Prefix + "manufacturer",
                () => L("profession"), () => L("profession_desc"),
                new Func<string>[] { () => L("gear"), () => L("supplies") },
                GiveStarterKit, iconKey: Id + ":manufacturer", skipIntro: true);
            Legacy.RegisterScenario();
            Scavenging.RegisterExpandedLoot();
            Log.Log("Cyberware Manufacturer registered.");
        }

        public void OnDisable()
        {
            if (!Enabled) return;
            Enabled = false;
            TypeHelper.ALL_TYPES_LIST.Remove(Items.CyberwareType);
            ModHook.OnModItemDirectoryInit -= RegisterItems;
            ModHook.OnGameLoadedLate -= Terminal.RestorePlacements;
            ModHook.OnGameLoadedLate -= Labels.RestoreSavedLabels;
            ModHook.OnGameLoadedLate -= CommissaryStock.Restore;
            ModHelper.RemoveStartingScenarios(Id);
            CommissaryStock.HideRows();
            Scavenging.RemoveExpandedLoot();
        }

        private static void RegisterItems(ModItemDirectory directory)
        {
            directory.Add(Items.Terminal, Terminal.Create);
            directory.Add(Items.Chip, Manufacturing.CreateChip);
            directory.Add(Items.Arm, Items.CreateArm);
            Legacy.Register(directory);
        }

        private static void GiveStarterKit()
        {
            var printer = Items.SpawnOwned("printer");
            var terminal = Items.SpawnOwned(Items.Terminal);
            foreach (var machine in new[] { printer, terminal })
            {
                InstallOrPlace(MachineHelper.GetBatterySlot(machine), Items.SpawnOwned(Items.Battery));
                Place(machine);
            }
            // Native printer panel order: battery, modules, material input, chip, output, note.
            var materialInput = MachineHelper.GetSlot(printer, 2);
            for (int i = 0; i < 4; i++)
            {
                var ingot = Items.SpawnOwned("metal_ingot");
                IngotPurityHelper.SetPurity(ingot, IngotPurityHelper.INGOT_PURITY_FAIR);
                InstallOrPlace(materialInput, ingot);
            }
            Place(Items.SpawnOwned("printer_module_metal"));
            Place(Items.SpawnOwned(Items.Chip));
            Place(Items.SpawnOwned("printer_chip_small_bottle"));
            Log.Log("Manufacturer starter kit placed.");
        }

        private static void InstallOrPlace(GraphNodeStorage slot, GameItem item)
        {
            if (slot == null || GraphUtils.TryAcceptAll(slot, item, item.unitCount) > 0) Place(item);
        }

        internal static bool Place(GameItem item)
        {
            ModHelper.MoveItemToBackCounter(item);
            if (item.parentInventory == null) ModHelper.MoveItemToInventory(item);
            return GraphUtils.DestroyIfUnplaced(item, "Cyberware Manufacturer");
        }

        internal static void Notify(string key) => StoreUIManager.Instance.Notify(L(key), "default");

        internal static string L(string key, params object[] values) => ModHelper.GetLocalized(Id, key, values);
    }
}
