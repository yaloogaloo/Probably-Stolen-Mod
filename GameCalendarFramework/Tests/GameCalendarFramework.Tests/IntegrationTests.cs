using System.Reflection;
using SampleCalendarConsumer;
using static GameCalendarFramework.Tests.TestRunner;

namespace GameCalendarFramework.Tests;

internal static class IntegrationTests
{
    public static void Run(TestRunner tests)
    {
        NativeCalendarFixture.Initialize();
        tests.Run("INTEGRATION 01: main menu, early first-day readiness and new-game hook deduplication", MainMenuAndNewGame);
        tests.Run("INTEGRATION 02: ordinary sleep Day 1 -> 2", () => Boundary(1, 2, "day,advanced"));
        tests.Run("INTEGRATION 03: week boundary Day 7 -> 8", () => Boundary(7, 8, "day,advanced,week"));
        tests.Run("INTEGRATION 04: month boundary Day 28 -> 29", () => Boundary(28, 29, "day,advanced,week,month"));
        tests.Run("INTEGRATION 05: year boundary Day 168 -> 169", () => Boundary(168, 169, "day,advanced,week,month,year"));
        tests.Run("INTEGRATION: second year boundary Day 336 -> 337", () => Boundary(336, 337, "day,advanced,week,month,year"));
        tests.Run("INTEGRATION 06: high-day legacy save", LegacySave);
        tests.Run("INTEGRATION 07: reloading the same month-start save three times", SameSave);
        tests.Run("INTEGRATION 08: switching save slots and returning to menu", SwitchSaves);
        tests.Run("INTEGRATION 09: disable, late attach and subscription deduplication", DisableAndEnable);
        tests.Run("INTEGRATION 10: waking deduplication, multi-day jump and rebase", JumpAndRebase);
        tests.Run("INTEGRATION 11: sample consumer load and month callback", SampleConsumer);
        tests.Run("INTEGRATION 12: throwing subscriber isolation", SubscriberFailure);
        tests.Run("INTEGRATION: window session follows native date and closes on save load", WindowLifecycle);
    }

    private static void MainMenuAndNewGame()
    {
        using var game = new Session();
        True(CalendarService.IsModEnabled);
        False(PlayerStore.HasInstance);
        AssertNotReady();
        True(NativeCalendarFixture.StationInstance.GetValue(null) == null);
        NativeCalendarFixture.CreateStore(0, 0);
        AssertNotReady();
        NativeCalendarFixture.InitializeNewGameDay();
        True(CalendarService.IsReady);
        Equal(CalendarCore.CreateDate(1, 1, 1), CalendarService.Today);
        True(CalendarService.TryGetToday(out CalendarDate today));
        Equal(CalendarWeekday.Monday, today.WeekdayEnum);
        True(CalendarService.TryGetAbsoluteDay(out long absoluteDay));
        Equal(0L, absoluteDay);
        True(CalendarService.TryGetVanillaDay(out int vanillaDay));
        Equal(1, vanillaDay);
        Equal("Year 1, Jan 1 · Mon", CalendarService.FormatToday());
        Equal("Y1 · Jan 1", CalendarService.FormatToday(compact: true));
        Equal("sync", game.EventOrder);
        Equal(CalendarSyncReason.NewGameStarted, game.Sync.Reason);
        NativeCalendarFixture.NewGame("apprentice");
        Equal("sync", game.EventOrder);
        Equal(1, game.Consumer.SyncCount);
        Equal(0, game.Consumer.MonthlyActionCount);
    }

    private static void Boundary(int from, int to, string expectedEventOrder)
    {
        using var game = new Session();
        game.Load(from);
        game.Order.Clear();
        NativeCalendarFixture.AdvanceDay();
        Equal(to, StoreStation.Instance.dayCounter);
        Equal((long)to, CalendarService.Today.VanillaDay);
        Equal(expectedEventOrder, game.EventOrder);
        Equal((long)from, game.Advance.PreviousDate.VanillaDay);
        Equal((long)to, game.Advance.CurrentDate.VanillaDay);
        Equal(1L, game.Advance.DaysAdvanced);
        False(game.Advance.IsMultiDayJump);
        Equal(to is 29 or 169 or 337, game.Advance.CrossedMonthBoundary);
        Equal(to is 169 or 337, game.Advance.CrossedYearBoundary);
        Equal(to is 29 or 169 or 337 ? 1 : 0, game.Consumer.MonthlyActionCount);
        if (to is 169 or 337)
        {
            True(game.Advance.ContainsMonthDay(1, 1));
            False(game.Advance.ContainsMonthDay(6, 28));
        }

        NativeCalendarFixture.Wake();
        Equal(expectedEventOrder, game.EventOrder);
    }

    private static void LegacySave()
    {
        using var game = new Session();
        game.Load(161);
        Equal(CalendarCore.CreateDate(1, 6, 21), CalendarService.Today);
        Equal(CalendarWeekday.Sunday, CalendarService.Today.WeekdayEnum);
        Equal(CalendarSyncReason.SaveLoaded, game.Sync.Reason);
        Equal("sync", game.EventOrder);
        Equal(0, game.Consumer.MonthlyActionCount);
    }

    private static void SameSave()
    {
        using var game = new Session();
        for (int i = 0; i < 3; i++)
            game.Load(29);

        Equal("sync,sync,sync", game.EventOrder);
        Equal(2, CalendarEventRegistry.GetEventsByMod("sample_calendar_consumer").Count);
        Equal(3, game.Consumer.SyncCount);
        Equal(0, game.Consumer.MonthlyActionCount);
        Equal(CalendarCore.CreateDate(1, 2, 1), CalendarService.Today);
    }

    private static void SwitchSaves()
    {
        using var game = new Session();
        game.Load(161, 1);
        Equal(161L, CalendarService.Today.VanillaDay);
        PlayerStore first = PlayerStore.Instance;
        game.Load(10, 2);
        True(ReferenceEquals(first, PlayerStore.Instance));
        Equal(10L, CalendarService.Today.VanillaDay);
        NativeCalendarFixture.CreateStore(10, 3);
        AssertNotReady();
        game.Load(337, 3);
        Equal(CalendarCore.CreateDate(3, 1, 1), CalendarService.Today);
        Equal("sync,sync,sync", game.EventOrder);
        PlayerStore.ResetData();
        StoreStation.ResetData();
        AssertNotReady();
        True(NativeCalendarFixture.StationInstance.GetValue(null) == null);
    }

    private static void DisableAndEnable()
    {
        using var game = new Session();
        game.Load(28);
        game.Order.Clear();
        game.Mod.OnDisable();
        game.Mod.OnDisable();
        False(CalendarService.IsModEnabled);
        AssertNotReady();
        Equal(null, ModHelper.Lookup<Func<int[]>>(CalendarFrameworkInfo.ModId, "get_today"));
        NativeCalendarFixture.AdvanceDay();
        NativeCalendarFixture.Wake();
        Equal(29, StoreStation.Instance.dayCounter);
        Equal(string.Empty, game.EventOrder);
        game.Mod.OnEnable();
        game.Mod.OnEnable();
        True(CalendarService.IsModEnabled);
        Equal("sync", game.EventOrder);
        Equal(CalendarSyncReason.LateAttach, game.Sync.Reason);
        Equal(29L, CalendarService.Today.VanillaDay);
        Equal(29, ModHelper.Lookup<Func<int[]>>(CalendarFrameworkInfo.ModId, "get_today")()[4]);
        Equal(0, game.Consumer.MonthlyActionCount);
        NativeCalendarFixture.AdvanceDay();
        Equal("sync,day,advanced", game.EventOrder);
    }

    private static void JumpAndRebase()
    {
        using var game = new Session();
        game.Load(25);
        game.Order.Clear();
        for (int i = 0; i < 4; i++)
        {
            NativeCalendarFixture.Wake();
            Equal(25L, CalendarService.Today.VanillaDay);
        }

        StoreStation.Instance.dayCounter = 34;
        Equal(34L, CalendarService.Today.VanillaDay);
        Equal(string.Empty, game.EventOrder);
        NativeCalendarFixture.AdvanceDay();
        Equal("day,advanced", game.EventOrder);
        Equal(35L, game.Advance.CurrentDate.VanillaDay);
        Equal(10L, game.Advance.DaysAdvanced);
        True(game.Advance.IsMultiDayJump && game.Advance.CrossedMonthBoundary);
        False(game.Advance.EnteredNewWeek || game.Advance.EnteredNewMonth || game.Advance.EnteredNewYear);
        True(game.Advance.ContainsMonthDay(2, 1));
        True(game.Advance.ContainsMonthDay(2, 7));
        False(game.Advance.ContainsMonthDay(1, 25));
        False(game.Advance.ContainsMonthDay(2, 8));
        Throws<ArgumentOutOfRangeException>(() => game.Advance.ContainsMonthDay(13, 1));
        NativeCalendarFixture.Wake();
        Equal("day,advanced", game.EventOrder);

        StoreStation.Instance.dayCounter = 6;
        Equal(6L, CalendarService.Today.VanillaDay);
        NativeCalendarFixture.Wake();
        NativeCalendarFixture.Wake();
        Equal("day,advanced,sync", game.EventOrder);
        Equal(CalendarSyncReason.ExternalRebase, game.Sync.Reason);
        Equal(0, game.Consumer.MonthlyActionCount);

        StoreStation.Instance.dayCounter = 0;
        AssertNotReady();
    }

    private static void SampleConsumer()
    {
        using var game = new Session();
        string id = CalendarFrameworkInfo.ModId;
        Equal(2, ModHelper.Lookup<Func<int>>(id, "api_version")());
        var isReady = ModHelper.Lookup<Func<bool>>(id, "is_ready");
        var getToday = ModHelper.Lookup<Func<int[]>>(id, "get_today");
        var getAbsoluteDay = ModHelper.Lookup<Func<long>>(id, "get_absolute_day");
        var formatToday = ModHelper.Lookup<Func<bool, string>>(id, "format_today");
        False(isReady());
        Equal(null, getToday());
        Equal(-1L, getAbsoluteDay());
        Equal(string.Empty, formatToday(false));

        game.Load(29);
        True(isReady());
        Equal("1,2,1,1,29", string.Join(",", getToday()));
        Equal(28L, getAbsoluteDay());
        Equal("Year 1, Feb 1 · Mon", formatToday(false));
        Equal(CalendarCore.CreateDate(1, 2, 1), game.Consumer.CurrentSnapshot);
        Equal(CalendarSyncReason.SaveLoaded, game.Consumer.LastSync.Reason);
        Equal(0, game.Consumer.MonthlyActionCount);
        game.Load(56);
        string message = null;
        void OnMonthMessage(string sender, object payload) => message = sender + ":" + string.Join(",", (int[])payload);
        const string listener = "sample_calendar_consumer";
        string channel = id + ":month_started";
        ModHelper.OnMessage(listener, channel, OnMonthMessage);
        try
        {
            NativeCalendarFixture.AdvanceDay();
        }
        finally
        {
            ModHelper.OffMessage(listener, channel, OnMonthMessage);
        }
        Equal(id + ":1,3,1,1,57", message);
        Equal(CalendarCore.CreateDate(1, 3, 1), game.Consumer.LastMonthStarted);
        Equal(1, game.Consumer.MonthlyActionCount);
        Equal(2, game.Consumer.SyncCount);
        game.Consumer.OnDisable();
        game.Load(84);
        NativeCalendarFixture.AdvanceDay();
        Equal(1, game.Consumer.MonthlyActionCount);
        Equal(2, game.Consumer.SyncCount);
        game.Consumer.OnEnable();
        game.Consumer.OnEnable();
        Equal(CalendarCore.CreateDate(1, 4, 1), game.Consumer.CurrentSnapshot);
        Equal(2, CalendarEventRegistry.GetEventsByMod("sample_calendar_consumer").Count);
        var view = new CalendarViewSession();
        view.Open(CalendarService.Today);
        True(view.MovePreviousMonth());
        True(view.MovePreviousMonth());
        view.SelectDay(14);
        Equal("Sample birthday", view.GetSelectedEvents().Single().Title);
        Equal(1, game.Consumer.MonthlyActionCount);
        Equal(85, StoreStation.Instance.dayCounter);
    }

    private static void WindowLifecycle()
    {
        using var game = new Session();
        game.Load(168);
        var field = typeof(CalendarWindowUI).GetField("session",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        var view = (CalendarViewSession)field.GetValue(null);
        view.Open(CalendarService.Today);
        True(view.MovePreviousMonth());
        NativeCalendarFixture.AdvanceDay();
        Equal((2, 1, 1), (view.ViewedYear, view.ViewedMonth, view.SelectedDay));
        game.Load(10, 2);
        False(view.IsOpen);
        Equal(10, StoreStation.Instance.dayCounter);
        view.Open(CalendarService.Today);
        game.Mod.OnDisable();
        False(view.IsOpen);
    }

    private static void SubscriberFailure()
    {
        using var game = new Session();
        game.Load(28);
        game.Order.Clear();
        int hits = 0;
        void Throw(CalendarDate _) => throw new InvalidOperationException("Intentional subscriber failure");
        void Receive(CalendarDate today)
        {
            Equal(29L, today.VanillaDay);
            Equal(today, CalendarService.Today);
            NativeCalendarFixture.Wake();
            hits++;
        }

        CalendarEvents.DayChanged += Throw;
        CalendarService.DayChanged += Receive;
        try
        {
            NativeCalendarFixture.AdvanceDay();
            Equal(1, hits);
            Equal("day,advanced,week,month", game.EventOrder);
            Equal(29, StoreStation.Instance.dayCounter);
        }
        finally
        {
            CalendarEvents.DayChanged -= Throw;
            CalendarService.DayChanged -= Receive;
        }
    }

    private static void AssertNotReady()
    {
        False(CalendarService.IsReady);
        False(CalendarService.TryGetToday(out CalendarDate date));
        Equal(default, date);
        False(CalendarService.TryGetAbsoluteDay(out long absoluteDay));
        Equal(-1L, absoluteDay);
        False(CalendarService.TryGetVanillaDay(out int vanillaDay));
        Equal(0, vanillaDay);
        Equal(string.Empty, CalendarService.FormatToday());
        Throws<InvalidOperationException>(() => _ = CalendarService.Today);
    }

    private sealed class Session : IDisposable
    {
        public ModEntry Mod { get; } = new();
        public SampleCalendarConsumerMod Consumer { get; } = new();
        public List<string> Order { get; } = new();
        public string EventOrder => string.Join(",", Order);
        public CalendarSyncInfo Sync { get; private set; }
        public CalendarDayChange Advance { get; private set; }

        public Session()
        {
            PlayerStore.ResetData();
            StoreStation.ResetData();
            CalendarService.DayChanged += OnDay;
            CalendarEvents.DayAdvanced += OnAdvance;
            CalendarService.WeekStarted += OnWeek;
            CalendarService.MonthStarted += OnMonth;
            CalendarService.YearStarted += OnYear;
            CalendarService.StateSynced += OnSync;
            Mod.Init(new ModManifest { ID = CalendarFrameworkInfo.ModId, Name = CalendarFrameworkInfo.ModName });
            Mod.OnEnable();
            Consumer.Init(new ModManifest { ID = "sample_calendar_consumer", Name = "Sample Calendar Consumer" });
            Consumer.OnEnable();
        }

        public void Load(int day, int slot = 1)
        {
            if (!PlayerStore.HasInstance)
                NativeCalendarFixture.CreateStore(0, slot);

            PlayerStore.Instance.saveSlotId = slot;
            NativeCalendarFixture.BeginLoad();
            AssertNotReady();
            StoreStation.Instance.dayCounter = day;
            AssertNotReady();
            NativeCalendarFixture.EndLoad();
        }

        private void OnDay(CalendarDate _) => Order.Add("day");
        private void OnWeek(CalendarDate _) => Order.Add("week");
        private void OnMonth(CalendarDate _) => Order.Add("month");
        private void OnYear(CalendarDate _) => Order.Add("year");
        private void OnSync(CalendarSyncInfo info) { Sync = info; Order.Add("sync"); }
        private void OnAdvance(CalendarDayChange change) { Advance = change; Order.Add("advanced"); }

        public void Dispose()
        {
            Consumer.OnDisable();
            Mod.OnDisable();
            CalendarService.DayChanged -= OnDay;
            CalendarEvents.DayAdvanced -= OnAdvance;
            CalendarService.WeekStarted -= OnWeek;
            CalendarService.MonthStarted -= OnMonth;
            CalendarService.YearStarted -= OnYear;
            CalendarService.StateSynced -= OnSync;
            PlayerStore.ResetData();
            StoreStation.ResetData();
        }
    }

}
