using System.Reflection;
using System.Runtime.CompilerServices;
using static GameCalendarFramework.Tests.TestRunner;

namespace GameCalendarFramework.Tests;

internal static class CalendarItemTests
{
    public static void Run(TestRunner tests)
    {
        tests.Run("ITEM: native directory hook, item metadata and activation guards", FactoryAndActivation);
        tests.Run("ITEM: original Network definition and disable cleanup", NetworkLifecycle);
    }

    private static void FactoryAndActivation()
    {
        var directory = (ModItemDirectory)RuntimeHelpers.GetUninitializedObject(typeof(ModItemDirectory));
        var factoryDict = new Dictionary<string, Func<GameItem>>();
        typeof(Directory<GameItem>).GetField("<factoryDictionary>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(directory, factoryDict);
        var hook = typeof(ModHook).GetMethod("FireOnModItemDirectoryInit", BindingFlags.Static | BindingFlags.NonPublic)
            .CreateDelegate<Action<ModItemDirectory>>();

        var mod = new ModEntry();
        mod.OnEnable();
        try
        {
            hook(directory);
            hook(directory);
            Equal(1, factoryDict.Count);
            Equal("Create", factoryDict[CalendarItem.ItemId].Method.Name);
            Equal(typeof(CalendarItem), factoryDict[CalendarItem.ItemId].Method.DeclaringType);

            // The native element constructor builds its Unity render tree. Use the original
            // GameItem base and run the production factory's configuration and callbacks.
            NativeCalendarFixture.CreateStore(28, 1);
            NativeCalendarFixture.EndLoad();
            var item = CalendarItem.Configure(new HeadlessItem(CalendarItem.ItemId));
            Equal((1, 1), (item.shape.globalWidth, item.shape.globalHeight));
            Equal(20L, item.unitValue);
            Equal(1, item.unitCount);
            True(item.IsTag("DOCUMENT"));
            True(item.IsGameItemType("DOCUMENT"));
            False(item.IsTag("IMPORTANT_TAG"));
            False(item.IsTag("GUIDE_PAPER_TAG"));
            Equal("paper_sheet_drag", item.soundDragStart);
            Equal("paper_sheet_drop", item.soundDragEnd);
            Equal("Calendar", item.name);
            item.name = "Old save name";
            CalendarItem.RefreshName(item, "zh-Hans");
            Equal("日历", item.name);
            True(item.shortDescription.EndsWith("双击打开查看。"));
            GeneralHelper.SetCustomName(item, "My calendar");
            CalendarItem.RefreshName(item, "en");
            Equal("日历", item.name);
            Equal("My calendar", item.GetDisplayName(true));
            GeneralHelper.RemoveCustomName(item);
            CalendarItem.RefreshName(item, "en");
            Equal("Calendar", item.name);
            True(item.shortDescription.EndsWith("Double-click to open."));
            False(item.mayActivateSlotItemFunc(item, null, null));
            False(item.canActivateSlotItemFunc(item, null, null));
            item.onActivateSlotItemFunc(item, null, null);
            False(GeneralHelper.IsItemOwned(item));

            GeneralHelper.SetItemOwned(item, true);
            True(item.mayActivateSlotItemFunc(item, null, null));
            True(item.canActivateSlotItemFunc(item, null, null));
            item.onActivateSlotItemFunc(item, null, null);
            Equal(1, item.unitCount);
            True(GeneralHelper.IsItemOwned(item));
            Equal(28, StoreStation.Instance.dayCounter);
            mod.OnDisable();
            False(item.canActivateSlotItemFunc(item, null, null));
        }
        finally
        {
            mod.OnDisable();
            PlayerStore.ResetData();
            StoreStation.ResetData();
            typeof(CalendarItem).GetField("itemDirectory", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, null);
        }
    }

    private static void NetworkLifecycle()
    {
        NativeCalendarFixture.CreateStore(7, 1);
        var mod = new ModEntry();
        try
        {
            mod.OnEnable();
            var order = PlayerStore.Instance.networkUpgrade[CalendarItem.OrderId];
            Equal(20, order.cost);
            Equal("Service", order.subtitle);
            Equal(CalendarFrameworkInfo.ModId + ":calendar", order.iconKey);
            Equal(1, order.cooldownDuration);
            True(order.isRepeatable);
            NativeCalendarFixture.EndLoad();
            Equal(1, PlayerStore.Instance.networkUpgrade.Count);
            mod.OnDisable();
            False(PlayerStore.Instance.networkUpgrade.ContainsKey(CalendarItem.OrderId));
            False(NetworkUpgradeList.UnlockActions.ContainsKey(CalendarItem.OrderId));
        }
        finally
        {
            mod.OnDisable();
            PlayerStore.ResetData();
            StoreStation.ResetData();
        }
    }

    private sealed class HeadlessItem : GameItem
    {
        public HeadlessItem(string id) : base(id, null) { }
        public override void Validate() { }
        public override void Destroy() { }
    }
}
