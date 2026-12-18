using static CyberwareManufacturer.Items;
using static CyberwareManufacturer.ModEntry;

namespace CyberwareManufacturer
{
    // Saved nodes address a machine's child inventories by index. These inactive factories
    // retain the slots needed to decode and recover the player's old possessions.
    internal static class Legacy
    {
        internal static void RegisterScenario() =>
            StartingScenario.Register(new StartingScenario
            {
                id = Id + ".hacker",
                source = Id,
                startType = NewGameData.StartType.MODDED,
                titleProvider = () => L("legacy_save"),
                descriptionProvider = () => L("legacy_desc"),
                iconKey = Id + ":manufacturer",
                hidden = true
            });

        internal static void Register(ModItemDirectory directory)
        {
            Add("terminal", () => Shell("terminal", new GameSlotInventory(2, 2), Modules(),
                new GameSlotInventory(2, 2), new GameSlotInventory(2, 2), new GameSlotInventory(2, 2)));
            Add("rack", () => Shell("rack", new GameGridInventory(4, 2), Modules(), new GameSlotInventory(2, 2)));
            Add("cooler", () => Shell("cooler", Modules(), new GameSlotInventory(2, 2), new GameSlotInventory(3, 3)));
            foreach (string key in new[] { "card", "disk", "disk_business", "disk_military" })
                Add(key, () => RetiredItem(key));

            void Add(string key, System.Func<GameItem> create) => directory.Add(Id + "." + key, create);
        }

        private static GameItem RetiredItem(string key)
        {
            var item = Make(Id + "." + key, "legacy", 0, key);
            item.onLoaded = restored =>
            {
                restored.name = L("legacy");
                restored.shortDescription = L("legacy_desc");
            };
            return item;
        }

        private static GameGridInventory Modules() =>
            new GameGridInventory(MachineHelper.DEFAULT_MODULE_BAY_CONFIG, MachineHelper.DEFAULT_MODULE_BAY_WIDTH);

        private static GameItem Shell(string key, params GameInventory[] slots)
        {
            var item = RetiredItem(key);
            var panels = System.Array.ConvertAll(slots, slot =>
            {
                // Saved children bypass placement filters. This keeps legacy storage withdraw-only.
                slot.mayInventoryAddItemFunc = (_, inv) => false;
                PixelElement element = slot is GameSlotInventory single ? single : (GameGridInventory)slot;
                return MachineHelper.Panel(L("recover"), element, "recover");
            });
            item.SetContentWindow(MachineHelper.CreateMachineryWindow(true, panels));
            return item;
        }
    }
}
