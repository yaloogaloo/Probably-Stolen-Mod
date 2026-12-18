using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

namespace GameCalendarFramework
{
    internal static class CalendarItem
    {
        internal const string ItemId = CalendarFrameworkInfo.ModId + ".calendar";
        internal const string OrderId = CalendarFrameworkInfo.ModId + ".order_calendar";
        private const string SpriteKey = "calendar";
        private const int Price = 20;
        private static ModItemDirectory itemDirectory;
        private static bool localeSubscribed;

        internal static void Enable()
        {
            ModHook.OnModItemDirectoryInit += RegisterFactory;
            ModHook.OnPlaceInventorInventoryItemLate += AddInventorOffer;
            ModHook.OnGameLoadedLate += RefreshOwnedNames;
            ModHook.OnGameLoadedEarly += RegisterOrder;
            ModHook.OnNewGameStarted += OnNewGame;

            if (!ReferenceEquals(itemDirectory, null) && itemDirectory != null)
                RegisterFactory(itemDirectory);
            RegisterOrder();
            RefreshOwnedNames();
        }

        internal static void Disable()
        {
            ModHook.OnModItemDirectoryInit -= RegisterFactory;
            ModHook.OnPlaceInventorInventoryItemLate -= AddInventorOffer;
            ModHook.OnGameLoadedLate -= RefreshOwnedNames;
            ModHook.OnGameLoadedEarly -= RegisterOrder;
            ModHook.OnNewGameStarted -= OnNewGame;
            ModHelper.RemoveNetworkUpgrades(CalendarFrameworkInfo.ModId);
            if (PlayerStore.HasInstance)
                PlayerStore.Instance.networkUpgrade?.Remove(OrderId);

            if (localeSubscribed)
            {
                LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
                localeSubscribed = false;
            }
        }

        private static void RegisterFactory(ModItemDirectory directory)
        {
            itemDirectory = directory;
            if (!directory.factoryDictionary.ContainsKey(ItemId))
                directory.Add(ItemId, Create);
        }

        private static GameItem Create() => Configure(ItemDirectory.CreateEmptyItem(ItemId));

        internal static GameItem Configure(GameItem item)
        {
            item.shape = new GridShapeBuilder(1, 1).SetDataFill(1).Build();
            item.modifiedShape = item.shape.Clone();

            if (!ReferenceEquals(UISettings.current, null) &&
                ModLoader.Mods.Any(mod => mod?.Manifest?.ID == CalendarFrameworkInfo.ModId &&
                    mod.Sprites.TryGetValue(SpriteKey, out var sprite) && sprite != null))
                item.SetSpriteAndShapeFromMod(CalendarFrameworkInfo.ModId, SpriteKey);

            // SetGameItemType also enables the tag of the same name.
            item.SetGameItemType("DOCUMENT");
            item.unitValue = Price;
            AudioHelper.InitPaperSheet(item);
            try { ModHelper.SetSource(item, CalendarFrameworkInfo.ModId, CalendarFrameworkInfo.ModName); }
            catch (Exception error) { ModEntry.ReportError("Set calendar item source", error); }

            ApplyName(item, CalendarDisplay.CurrentLocale()?.Identifier.Code);
            item.mayActivateSlotItemFunc = CanOpen;
            item.canActivateSlotItemFunc = CanOpen;
            item.onActivateSlotItemFunc = Activate;
            return item;
        }

        internal static bool CanOpen(GameItem item, GameInventory _, SlotMarker __) =>
            ModEntry.Enabled && IsCalendar(item) && GeneralHelper.IsItemEffectivelyOwned(item) && HealthData.CanRead();

        private static void Activate(GameItem item, GameInventory inventory, SlotMarker slot)
        {
            if (CanOpen(item, inventory, slot))
                CalendarWindowUI.Open();
        }

        private static bool IsCalendar(GameItem item) => item != null && item.identifier == ItemId;

        private static void OnNewGame(string _)
        {
            RegisterOrder();
            RefreshOwnedNames();
        }

        private static void RefreshOwnedNames()
        {
            var emporium = EmporiumEntry.Instance;
            if (ReferenceEquals(emporium, null) || emporium == null || emporium.invElement == null)
                return;

            if (!localeSubscribed)
            {
                LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
                localeSubscribed = true;
            }
            OnLocaleChanged(CalendarDisplay.CurrentLocale());
        }

        private static void OnLocaleChanged(Locale locale)
        {
            var emporium = EmporiumEntry.Instance;
            if (emporium == null || emporium.invElement == null)
                return;

            string code = locale?.Identifier.Code;
            foreach (GameItem item in emporium.GetAllOwnedItems(false, true))
                RefreshName(item, code);
        }

        internal static void RefreshName(GameItem item, string localeCode)
        {
            if (IsCalendar(item) && !GeneralHelper.HasCustomName(item))
                ApplyName(item, localeCode);
        }

        private static void ApplyName(GameItem item, string localeCode)
        {
            bool chinese = CalendarDate.IsChineseLocale(localeCode);
            item.name = chinese ? "日历" : "Calendar";
            item.shortDescription = chinese
                ? "记录空间站六个月纪年与日程事件的纸质日历。双击打开查看。"
                : "A six-month station calendar showing dates and scheduled events. Double-click to open.";
        }

        private static void AddInventorOffer(List<GameItem> ownedItems)
        {
            if (!ModEntry.Enabled || !PlayerStore.HasInstance || ownedItems.Any(IsCalendar) ||
                DirectoryMaster.GetFactory<GameItem>(ItemId) == null)
                return;

            var emporium = EmporiumEntry.Instance;
            if (emporium != null && emporium.frontInvinvElement != null &&
                GraphUtils.FindAllChildrenType<GameItem>(emporium.frontInvinvElement, IsCalendar, null).Count == 0)
                PlayerStore.Instance.TryAddDirectSellingItemToTable(ItemId, false, false, false, 0);
        }

        private static void RegisterOrder()
        {
            // The registration API reads PlayerStore.Instance, which constructs a store on demand.
            if (!ModEntry.Enabled || !PlayerStore.HasInstance)
                return;

            ModHelper.AddNetworkUpgrade(CalendarFrameworkInfo.ModId, OrderId, Price, "Service",
                () => ChineseLocale() ? "订购日历" : "Order a calendar",
                () => ChineseLocale() ? "购买一本纸质日历并送至店内。" : "Have a paper calendar delivered to your shop.",
                Deliver, iconKey: CalendarFrameworkInfo.ModId + ":" + SpriteKey, cooldownDays: 1);
        }

        private static bool ChineseLocale() => CalendarDate.IsChineseLocale(CalendarDisplay.CurrentLocale()?.Identifier.Code);

        private static void Deliver()
        {
            if (!ModEntry.Enabled || !PlayerStore.HasInstance)
                return;

            GameItem item = null;
            try
            {
                var emporium = EmporiumEntry.Instance;
                if (emporium != null && emporium.invElement != null && DirectoryMaster.GetFactory<GameItem>(ItemId) != null)
                {
                    item = DirectoryMaster.Item(ItemId, true);
                    GraphUtils.EmporiumTryAdd(emporium.invElement, item);
                }
            }
            catch (Exception error)
            {
                ModEntry.ReportError("Deliver calendar order", error);
            }

            if (item?.parentInventory != null)
                return;

            ModHelper.AddCredit(Price, false);
            GraphUtils.DestroyIfUnplaced(item, "Calendar order refunded");
        }
    }
}
