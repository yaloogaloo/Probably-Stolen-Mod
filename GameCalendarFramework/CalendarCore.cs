using System;

namespace GameCalendarFramework
{
    public static class CalendarCore
    {
        public const int DaysPerWeek = 7;
        public const int WeeksPerMonth = 4;
        public const int DaysPerMonth = DaysPerWeek * WeeksPerMonth;
        public const int MonthsPerYear = 6;
        public const int DaysPerYear = DaysPerMonth * MonthsPerYear;
        public const int MinYear = 1;
        public const int MaxYear = int.MaxValue;
        public const long MinAbsoluteDay = 0L;
        public const long MaxAbsoluteDay = ((long)MaxYear - 1L) * DaysPerYear + DaysPerYear - 1L;

        public static CalendarDate FromAbsoluteDay(long day)
        {
            if (day < MinAbsoluteDay || day > MaxAbsoluteDay)
                throw new ArgumentOutOfRangeException(nameof(day), day, "Absolute day is outside the supported calendar.");

            int dayInYear = (int)(day % DaysPerYear);
            return new CalendarDate((int)(day / DaysPerYear) + 1, dayInYear / DaysPerMonth + 1,
                dayInYear % DaysPerMonth + 1, dayInYear % DaysPerWeek + 1, day);
        }

        public static long ToAbsoluteDay(int year, int month, int day)
        {
            if (year < MinYear)
                throw new ArgumentOutOfRangeException(nameof(year), year, "Year must be positive.");
            ValidateMonthDay(month, day);
            return ((long)year - 1L) * DaysPerYear + (month - 1) * DaysPerMonth + day - 1;
        }

        public static CalendarDate CreateDate(int year, int month, int day) => FromAbsoluteDay(ToAbsoluteDay(year, month, day));

        public static bool TryCreateDate(int year, int month, int day, out CalendarDate date)
        {
            date = IsValidDate(year, month, day) ? CreateDate(year, month, day) : default;
            return date.IsValid;
        }

        public static bool IsValidDate(int year, int month, int day) => year >= MinYear &&
            month >= 1 && month <= MonthsPerYear && day >= 1 && day <= DaysPerMonth;

        public static CalendarDate FromVanillaDay(int vanillaDay)
        {
            if (vanillaDay < 1)
                throw new ArgumentOutOfRangeException(nameof(vanillaDay), vanillaDay, "Vanilla day must be positive.");
            return FromAbsoluteDay(vanillaDay - 1L);
        }

        public static bool TryFromVanillaDay(int vanillaDay, out CalendarDate date)
        {
            date = vanillaDay >= 1 ? FromVanillaDay(vanillaDay) : default;
            return date.IsValid;
        }

        public static CalendarDate AddDays(CalendarDate date, long days)
        {
            ValidateDate(date, nameof(date));
            return FromAbsoluteDay(checked(date.AbsoluteDay + days));
        }

        public static int DaysBetween(CalendarDate from, CalendarDate to) => checked((int)DaysBetweenLong(from, to));

        public static long DaysBetweenLong(CalendarDate from, CalendarDate to)
        {
            ValidateDate(from, nameof(from));
            ValidateDate(to, nameof(to));
            return to.AbsoluteDay - from.AbsoluteDay;
        }

        public static bool IsSameWeek(CalendarDate a, CalendarDate b) =>
            IsSamePeriod(a, b, DaysPerWeek);

        public static bool IsSameMonth(CalendarDate a, CalendarDate b) =>
            IsSamePeriod(a, b, DaysPerMonth);

        public static bool IsSameYear(CalendarDate a, CalendarDate b) =>
            IsSamePeriod(a, b, DaysPerYear);

        private static bool IsSamePeriod(CalendarDate a, CalendarDate b, int days)
        {
            ValidateDate(a, nameof(a));
            ValidateDate(b, nameof(b));
            return a.AbsoluteDay / days == b.AbsoluteDay / days;
        }

        public static bool IsBirthday(CalendarDate today, int month, int day)
        {
            ValidateDate(today, nameof(today));
            ValidateMonthDay(month, day);
            return today.Month == month && today.Day == day;
        }

        internal static void ValidateDate(CalendarDate date, string parameterName)
        {
            if (!date.IsValid)
                throw new ArgumentOutOfRangeException(parameterName, "Calendar date is uninitialized or outside the supported calendar.");
        }

        private static void ValidateMonthDay(int month, int day)
        {
            if (month < 1 || month > MonthsPerYear)
                throw new ArgumentOutOfRangeException(nameof(month), month, "Month must be in 1..6.");
            if (day < 1 || day > DaysPerMonth)
                throw new ArgumentOutOfRangeException(nameof(day), day, "Day must be in 1..28.");
        }
    }
}
