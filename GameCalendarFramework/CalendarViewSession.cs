using System;
using System.Collections.Generic;

namespace GameCalendarFramework
{
    public enum CalendarDayVisualState { Past, Today, Future }

    public readonly struct CalendarDaySummary
    {
        internal CalendarDaySummary(CalendarDate date, CalendarDayVisualState state, int eventCount)
        {
            Date = date;
            State = state;
            EventCount = eventCount;
        }

        public CalendarDate Date { get; }
        public CalendarDayVisualState State { get; }
        public int EventCount { get; }
    }

    public sealed class CalendarViewSession
    {
        public bool IsOpen { get; private set; }
        public CalendarDate Today { get; private set; }
        public int ViewedYear => Today.Year;
        public int ViewedMonth { get; private set; }
        public int SelectedDay { get; private set; }
        public bool CanMovePreviousMonth => IsOpen && ViewedMonth > 1;
        public bool CanMoveNextMonth => IsOpen && ViewedMonth < CalendarCore.MonthsPerYear;

        public void Open(CalendarDate today)
        {
            CalendarCore.ValidateDate(today, nameof(today));
            Today = today;
            ViewedMonth = today.Month;
            SelectedDay = today.Day;
            IsOpen = true;
        }

        public void Close() => IsOpen = false;

        public bool MovePreviousMonth() => CanMovePreviousMonth && MoveMonth(ViewedMonth - 1);
        public bool MoveNextMonth() => CanMoveNextMonth && MoveMonth(ViewedMonth + 1);

        public void SelectDay(int day)
        {
            if (day < 1 || day > CalendarCore.DaysPerMonth)
                throw new ArgumentOutOfRangeException(nameof(day));
            if (IsOpen)
                SelectedDay = day;
        }

        public void SyncAuthoritativeToday(CalendarDate newToday)
        {
            CalendarCore.ValidateDate(newToday, nameof(newToday));
            if (IsOpen && newToday != Today)
                Open(newToday);
        }

        public CalendarDayVisualState GetDayVisualState(int day) => VisualState(CalendarCore.CreateDate(ViewedYear, ViewedMonth, day));

        public IReadOnlyList<CalendarDaySummary> GetMonthSummary()
        {
            if (!IsOpen)
                return Array.Empty<CalendarDaySummary>();

            var counts = new int[CalendarCore.DaysPerMonth];
            foreach (CalendarEventDefinition entry in CalendarEventRegistry.GetEventsForMonth(ViewedYear, ViewedMonth))
                counts[entry.Day - 1]++;

            var summary = new CalendarDaySummary[CalendarCore.DaysPerMonth];
            for (int i = 0; i < summary.Length; i++)
            {
                CalendarDate date = CalendarCore.CreateDate(ViewedYear, ViewedMonth, i + 1);
                summary[i] = new CalendarDaySummary(date, VisualState(date), counts[i]);
            }

            return Array.AsReadOnly(summary);
        }

        public IReadOnlyList<CalendarEventDefinition> GetSelectedEvents() => IsOpen
            ? CalendarEventRegistry.GetEventsForDate(ViewedYear, ViewedMonth, SelectedDay)
            : Array.Empty<CalendarEventDefinition>();

        private bool MoveMonth(int month)
        {
            ViewedMonth = month;
            SelectedDay = month == Today.Month ? Today.Day : 1;
            return true;
        }

        private CalendarDayVisualState VisualState(CalendarDate date) => date < Today
            ? CalendarDayVisualState.Past : date == Today ? CalendarDayVisualState.Today : CalendarDayVisualState.Future;
    }
}
