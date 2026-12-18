using System;

namespace GameCalendarFramework
{
    public static class CalendarFrameworkInfo
    {
        public const string ModId = "game_calendar_framework";
        public const string ModName = "Game Calendar Framework";
        public const string Version = "0.2.0";
        public const int ApiVersion = 2;
    }

    public enum CalendarWeekday
    {
        Monday = 1, Tuesday, Wednesday, Thursday, Friday, Saturday, Sunday
    }

    public readonly struct CalendarDate : IEquatable<CalendarDate>, IComparable<CalendarDate>
    {
        private static readonly string[] EnglishMonths =
            { "Jan", "Feb", "Mar", "Apr", "May", "Jun" };
        private static readonly string[] EnglishWeekdays = { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };
        private static readonly string[] ChineseWeekdays = { "周一", "周二", "周三", "周四", "周五", "周六", "周日" };

        internal CalendarDate(int year, int month, int day, int weekday, long absoluteDay)
        {
            Year = year;
            Month = month;
            Day = day;
            Weekday = weekday;
            AbsoluteDay = absoluteDay;
        }

        public int Year { get; }
        public int Month { get; }
        public int Day { get; }
        public int Weekday { get; }
        public long AbsoluteDay { get; }
        public bool IsValid => CalendarCore.IsValidDate(Year, Month, Day) && Weekday >= 1 && Weekday <= CalendarCore.DaysPerWeek;
        public CalendarWeekday WeekdayEnum => (CalendarWeekday)Weekday;
        public long VanillaDay => checked(AbsoluteDay + 1L);
        public int WeekOfMonth => IsValid ? (Day - 1) / CalendarCore.DaysPerWeek + 1 : 0;
        public int WeekOfYear => IsValid ? (DayOfYear - 1) / CalendarCore.DaysPerWeek + 1 : 0;
        public int DayOfYear => IsValid ? (Month - 1) * CalendarCore.DaysPerMonth + Day : 0;
        public int SeasonIndex => IsValid ? (DayOfYear - 1) / 42 + 1 : 0;
        public bool IsFirstDayOfWeek => IsValid && Weekday == (int)CalendarWeekday.Monday;
        public bool IsFirstDayOfMonth => IsValid && Day == 1;
        public bool IsFirstDayOfYear => IsValid && Month == 1 && Day == 1;

        public bool IsMonthDay(int month, int day) => CalendarCore.IsBirthday(this, month, day);

        public string FormatChinese(bool compact = false)
        {
            CalendarCore.ValidateDate(this, "date");
            string date = FormattableString.Invariant($"第{Year}年 {Month}月{Day}日");
            return compact ? date : date + " · " + ChineseWeekdays[Weekday - 1];
        }

        public string FormatEnglish(bool compact = false)
        {
            CalendarCore.ValidateDate(this, "date");
            string month = EnglishMonthName(Month);
            return compact
                ? FormattableString.Invariant($"Y{Year} · {month} {Day}")
                : FormattableString.Invariant($"Year {Year}, {month} {Day} · {EnglishWeekdays[Weekday - 1]}");
        }

        public string Format(string localeCode = "en", bool compact = false) =>
            IsChineseLocale(localeCode) ? FormatChinese(compact) : FormatEnglish(compact);

        public override string ToString() => IsValid ? FormatEnglish(false) : "<Uninitialized CalendarDate>";

        internal static string EnglishMonthName(int month) => EnglishMonths[month - 1];

        internal static bool IsChineseLocale(string code) =>
            string.Equals(code, "zh", StringComparison.OrdinalIgnoreCase) ||
            (code != null && (code.StartsWith("zh-", StringComparison.OrdinalIgnoreCase) ||
                              code.StartsWith("zh_", StringComparison.OrdinalIgnoreCase)));

        public int CompareTo(CalendarDate other) => IsValid == other.IsValid
            ? AbsoluteDay.CompareTo(other.AbsoluteDay)
            : IsValid.CompareTo(other.IsValid);

        public bool Equals(CalendarDate other) => AbsoluteDay == other.AbsoluteDay && IsValid == other.IsValid;
        public override bool Equals(object obj) => obj is CalendarDate other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(AbsoluteDay, IsValid);
        public static bool operator ==(CalendarDate left, CalendarDate right) => left.Equals(right);
        public static bool operator !=(CalendarDate left, CalendarDate right) => !left.Equals(right);
        public static bool operator <(CalendarDate left, CalendarDate right) => left.CompareTo(right) < 0;
        public static bool operator <=(CalendarDate left, CalendarDate right) => left.CompareTo(right) <= 0;
        public static bool operator >(CalendarDate left, CalendarDate right) => left.CompareTo(right) > 0;
        public static bool operator >=(CalendarDate left, CalendarDate right) => left.CompareTo(right) >= 0;
    }
}
