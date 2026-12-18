using static GameCalendarFramework.Tests.TestRunner;

namespace GameCalendarFramework.Tests;

internal static class ViewSessionTests
{
    public static void Run(TestRunner tests)
    {
        tests.Run("VIEW: all six months, fixed year, day states and selection", StateMatrix);
        tests.Run("VIEW: close/reopen, new day, cross-year and save sync", Synchronization);
        tests.Run("VIEW: month summaries and sorted display without gameplay effects", Events);
    }

    private static void StateMatrix()
    {
        for (int todayMonth = 1; todayMonth <= 6; todayMonth++)
        for (int todayDay = 1; todayDay <= 28; todayDay++)
        {
            var view = new CalendarViewSession();
            view.Open(CalendarCore.CreateDate(4, todayMonth, todayDay));
            Equal((4, todayMonth, todayDay), (view.ViewedYear, view.ViewedMonth, view.SelectedDay));
            while (view.MovePreviousMonth()) { }
            Equal(1, view.ViewedMonth);
            False(view.CanMovePreviousMonth);
            False(view.MovePreviousMonth());
            for (int month = 1; month <= 6; month++)
            {
                Equal((4, month), (view.ViewedYear, view.ViewedMonth));
                Equal(month == todayMonth ? todayDay : 1, view.SelectedDay);
                for (int day = 1; day <= 28; day++)
                {
                    int cmp = (month, day).CompareTo((todayMonth, todayDay));
                    Equal(cmp < 0 ? CalendarDayVisualState.Past : cmp == 0 ? CalendarDayVisualState.Today
                        : CalendarDayVisualState.Future, view.GetDayVisualState(day));
                }
                view.SelectDay(28);
                Equal(28, view.SelectedDay);
                Equal(month < 6, view.MoveNextMonth());
            }

            False(view.CanMoveNextMonth);
            Equal((4, 6), (view.ViewedYear, view.ViewedMonth));
            Throws<ArgumentOutOfRangeException>(() => view.GetDayVisualState(29));
            Throws<ArgumentOutOfRangeException>(() => view.SelectDay(0));
        }
    }

    private static void Synchronization()
    {
        var view = new CalendarViewSession();
        Throws<ArgumentOutOfRangeException>(() => view.Open(default));
        var last = CalendarCore.FromVanillaDay(168);
        view.Open(last);
        True(view.MovePreviousMonth());
        view.Open(last);
        Equal((1, 6, 28), (view.ViewedYear, view.ViewedMonth, view.SelectedDay));
        True(view.MovePreviousMonth());
        view.SyncAuthoritativeToday(last);
        Equal(5, view.ViewedMonth);
        view.Close();
        False(view.IsOpen);
        False(view.MoveNextMonth());
        False(view.MovePreviousMonth());
        Equal(0, view.GetMonthSummary().Count);
        view.Open(last);
        Equal((1, 6, 28), (view.ViewedYear, view.ViewedMonth, view.SelectedDay));
        view.SyncAuthoritativeToday(CalendarCore.FromVanillaDay(169));
        Equal((2, 1, 1), (view.ViewedYear, view.ViewedMonth, view.SelectedDay));
        Equal(CalendarDayVisualState.Today, view.GetDayVisualState(1));
        True(view.MoveNextMonth());
        view.SyncAuthoritativeToday(CalendarCore.FromVanillaDay(170));
        Equal((2, 1, 2), (view.ViewedYear, view.ViewedMonth, view.SelectedDay));
        view.SyncAuthoritativeToday(CalendarCore.FromVanillaDay(33));
        Equal((1, 2, 5), (view.ViewedYear, view.ViewedMonth, view.SelectedDay));
    }

    private static void Events()
    {
        const string owner = "unit_view";
        int calls = 0;
        void DayChanged(CalendarDate _) => calls++;
        CalendarEvents.DayChanged += DayChanged;
        try
        {
            CalendarEventRegistry.Register(CalendarEventDefinition.CreateAnnual(owner, "view.low", "Low", "", 2, 5, displayPriority: 1));
            CalendarEventRegistry.Register(CalendarEventDefinition.CreateSingleYear(owner, "view.high", "High", "", 2, 2, 5, displayPriority: 5));
            var view = new CalendarViewSession();
            var today = CalendarCore.CreateDate(2, 3, 1);
            view.Open(today);
            True(view.MovePreviousMonth());
            var summary = view.GetMonthSummary();
            Equal(28, summary.Count);
            Equal(2, summary[4].EventCount);
            Equal(CalendarDayVisualState.Past, summary[4].State);
            Equal(CalendarCore.CreateDate(2, 2, 5), summary[4].Date);
            view.SelectDay(5);
            Equal("view.high,view.low", string.Join(",", view.GetSelectedEvents().Select(e => e.EventId)));
            True(view.MoveNextMonth());
            True(view.MoveNextMonth());
            Equal(CalendarDayVisualState.Future, view.GetMonthSummary()[0].State);
            Equal(0, view.GetSelectedEvents().Count);
            Equal(today, view.Today);
            Equal(0, calls);
        }
        finally
        {
            CalendarEvents.DayChanged -= DayChanged;
            CalendarEventRegistry.UnregisterAll(owner);
        }
    }
}
