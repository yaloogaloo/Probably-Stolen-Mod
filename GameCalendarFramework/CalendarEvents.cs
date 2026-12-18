using System;

namespace GameCalendarFramework
{
    public enum CalendarSyncReason
    {
        NewGameStarted, SaveLoaded, ExternalRebase, LateAttach
    }

    public readonly struct CalendarSyncInfo
    {
        internal CalendarSyncInfo(CalendarDate currentDate, CalendarSyncReason reason)
        {
            CurrentDate = currentDate;
            Reason = reason;
        }

        public CalendarDate CurrentDate { get; }
        public CalendarSyncReason Reason { get; }
    }

    public readonly struct CalendarDayChange
    {
        internal CalendarDayChange(CalendarDate previousDate, CalendarDate currentDate)
        {
            PreviousDate = previousDate;
            CurrentDate = currentDate;
        }

        public CalendarDate PreviousDate { get; }
        public CalendarDate CurrentDate { get; }
        public long DaysAdvanced => CurrentDate.AbsoluteDay - PreviousDate.AbsoluteDay;
        public bool IsMultiDayJump => DaysAdvanced > 1;

        // Entered flags describe the landing day. Crossed flags describe the whole interval.
        public bool EnteredNewWeek => CurrentDate.IsFirstDayOfWeek;
        public bool EnteredNewMonth => CurrentDate.IsFirstDayOfMonth;
        public bool EnteredNewYear => CurrentDate.IsFirstDayOfYear;
        public bool CrossedMonthBoundary => PreviousDate.Year != CurrentDate.Year || PreviousDate.Month != CurrentDate.Month;
        public bool CrossedYearBoundary => PreviousDate.Year != CurrentDate.Year;

        public bool ContainsMonthDay(int month, int day)
        {
            long offsetInYear = CalendarCore.ToAbsoluteDay(CalendarCore.MinYear, month, day);
            if (!PreviousDate.IsValid || !CurrentDate.IsValid)
                return false;

            long firstMatch = (PreviousDate.Year - 1L) * CalendarCore.DaysPerYear + offsetInYear;
            if (firstMatch <= PreviousDate.AbsoluteDay)
                firstMatch += CalendarCore.DaysPerYear;
            return firstMatch <= CurrentDate.AbsoluteDay;
        }
    }

    public static class CalendarEvents
    {
        public static event Action<CalendarDate> DayChanged;
        public static event Action<CalendarDate> WeekStarted;
        public static event Action<CalendarDate> MonthStarted;
        public static event Action<CalendarDate> YearStarted;
        public static event Action<CalendarDayChange> DayAdvanced;
        public static event Action<CalendarSyncInfo> StateSynced;

        internal static void PublishAdvance(CalendarDayChange change)
        {
            CalendarDate date = change.CurrentDate;
            PublishDate(DayChanged, date, "day_changed");
            Publish(DayAdvanced, change, nameof(DayAdvanced));
            if (change.EnteredNewWeek)
                PublishDate(WeekStarted, date, "week_started");
            if (change.EnteredNewMonth)
                PublishDate(MonthStarted, date, "month_started");
            if (change.EnteredNewYear)
                PublishDate(YearStarted, date, "year_started");
        }

        internal static void PublishSync(CalendarSyncInfo sync)
        {
            Publish(StateSynced, sync, nameof(StateSynced));
            CalendarDate date = sync.CurrentDate;
            ModEntry.Broadcast("state_synced", new[] { date.Year, date.Month, date.Day, date.Weekday,
                (int)date.VanillaDay, (int)sync.Reason });
        }

        private static void PublishDate(Action<CalendarDate> handlers, CalendarDate date, string channel)
        {
            Publish(handlers, date, channel);
            ModEntry.Broadcast(channel, ModEntry.DatePayload(date));
        }

        private static void Publish<T>(Action<T> handlers, T value, string name)
        {
            if (handlers == null)
                return;

            foreach (Action<T> handler in handlers.GetInvocationList())
            {
                try
                {
                    handler(value);
                }
                catch (Exception error)
                {
                    ModEntry.ReportError("Calendar event " + name, error);
                }
            }
        }
    }
}
