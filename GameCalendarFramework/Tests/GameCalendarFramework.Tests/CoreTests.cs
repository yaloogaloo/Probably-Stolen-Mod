using static GameCalendarFramework.Tests.TestRunner;

namespace GameCalendarFramework.Tests;

internal static class CoreTests
{
    public static void Run(TestRunner tests)
    {
        tests.Run("CORE UNIT: ten day references", Baselines);
        tests.Run("CORE UNIT: all days in six years round trip", RoundTrip);
        tests.Run("CORE UNIT: maximum date and large day indices", Maximum);
        tests.Run("CORE UNIT: invalid inputs and default date", Invalid);
        tests.Run("CORE UNIT: overflow and signed day arithmetic", Arithmetic);
        tests.Run("CORE UNIT: periods, anniversaries and seasonal indices", Periods);
        tests.Run("CORE UNIT: full and compact Chinese and English", Formatting);
    }

    private static void Baselines()
    {
        var values = new (int Vanilla, int Year, int Month, int Day, CalendarWeekday Weekday)[]
        {
            (1, 1, 1, 1, CalendarWeekday.Monday),
            (28, 1, 1, 28, CalendarWeekday.Sunday),
            (29, 1, 2, 1, CalendarWeekday.Monday),
            (140, 1, 5, 28, CalendarWeekday.Sunday),
            (141, 1, 6, 1, CalendarWeekday.Monday),
            (161, 1, 6, 21, CalendarWeekday.Sunday),
            (168, 1, 6, 28, CalendarWeekday.Sunday),
            (169, 2, 1, 1, CalendarWeekday.Monday),
            (336, 2, 6, 28, CalendarWeekday.Sunday),
            (337, 3, 1, 1, CalendarWeekday.Monday)
        };

        foreach (var value in values)
        {
            var date = CalendarCore.FromVanillaDay(value.Vanilla);
            Equal(value.Year, date.Year);
            Equal(value.Month, date.Month);
            Equal(value.Day, date.Day);
            Equal(value.Weekday, date.WeekdayEnum);
            Equal((int)value.Weekday, date.Weekday);
            Equal((long)value.Vanilla, date.VanillaDay);
            Equal(value.Vanilla - 1L, date.AbsoluteDay);
        }
    }

    private static void RoundTrip()
    {
        foreach (int year in new[] { 1, 2, 3, 4, 1_000_000_000, int.MaxValue })
        {
            for (int month = 1; month <= CalendarCore.MonthsPerYear; month++)
            for (int day = 1; day <= CalendarCore.DaysPerMonth; day++)
            {
                long index = ((long)year - 1) * 168 + (month - 1) * 28 + day - 1;
                True(CalendarCore.TryCreateDate(year, month, day, out CalendarDate date));
                Equal((year, month, day), (date.Year, date.Month, date.Day));
                Equal(index, date.AbsoluteDay);
                Equal((int)(index % 7) + 1, date.Weekday);
                Equal(index, CalendarCore.ToAbsoluteDay(year, month, day));
                Equal(date, CalendarCore.FromAbsoluteDay(index));
                Equal(date.GetHashCode(), CalendarCore.CreateDate(year, month, day).GetHashCode());
            }
        }
    }

    private static void Maximum()
    {
        long max = (int.MaxValue - 1L) * 168 + 167;
        Equal(max, CalendarCore.MaxAbsoluteDay);
        var date = CalendarCore.FromAbsoluteDay(max);
        Equal((int.MaxValue, 6, 28, CalendarWeekday.Sunday), (date.Year, date.Month, date.Day, date.WeekdayEnum));
        Equal(max + 1, date.VanillaDay);
        True(CalendarCore.TryFromVanillaDay(int.MaxValue, out CalendarDate vanilla));
        Equal((long)int.MaxValue, vanilla.VanillaDay);
        True(vanilla < date && date > vanilla && vanilla <= date && date >= vanilla);
        True(vanilla != date && date == CalendarCore.CreateDate(int.MaxValue, 6, 28));
        Throws<ArgumentOutOfRangeException>(() => CalendarCore.FromAbsoluteDay(max + 1));
        Throws<ArgumentOutOfRangeException>(() => CalendarCore.AddDays(date, 1));
    }

    private static void Invalid()
    {
        foreach (var input in new[] { (0, 1, 1), (-1, 1, 1), (1, 0, 1), (1, 13, 1), (1, 1, 0), (1, 1, 29) })
        {
            var (year, month, day) = input;
            False(CalendarCore.TryCreateDate(year, month, day, out CalendarDate date));
            Equal(default, date);
            False(CalendarCore.IsValidDate(year, month, day));
            Throws<ArgumentOutOfRangeException>(() => CalendarCore.ToAbsoluteDay(year, month, day));
        }

        CalendarDate valid = CalendarCore.FromVanillaDay(1);
        for (int invalidMonth = 7; invalidMonth <= 12; invalidMonth++)
        {
            False(CalendarCore.IsValidDate(1, invalidMonth, 1));
            False(CalendarCore.TryCreateDate(1, invalidMonth, 1, out _));
            Throws<ArgumentOutOfRangeException>(() => CalendarCore.CreateDate(1, invalidMonth, 1));
            Throws<ArgumentOutOfRangeException>(() => CalendarCore.ToAbsoluteDay(1, invalidMonth, 1));
            Throws<ArgumentOutOfRangeException>(() => CalendarCore.IsBirthday(valid, invalidMonth, 1));
            Throws<ArgumentOutOfRangeException>(() => valid.IsMonthDay(invalidMonth, 1));
            Throws<ArgumentOutOfRangeException>(() => default(CalendarDayChange).ContainsMonthDay(invalidMonth, 1));
        }

        False(CalendarCore.TryFromVanillaDay(0, out _));
        False(CalendarCore.TryFromVanillaDay(-1, out _));
        Throws<ArgumentOutOfRangeException>(() => CalendarCore.FromVanillaDay(0));
        Throws<ArgumentOutOfRangeException>(() => CalendarCore.FromAbsoluteDay(-1));
        CalendarDate unset = default;
        CalendarDate first = CalendarCore.FromAbsoluteDay(0);
        False(unset.IsValid);
        Equal(0, unset.WeekOfMonth);
        False(unset.IsFirstDayOfWeek);
        False(unset.IsFirstDayOfMonth);
        False(unset.IsFirstDayOfYear);
        Equal("<Uninitialized CalendarDate>", unset.ToString());
        True(unset != first && unset < first);
        Throws<ArgumentOutOfRangeException>(() => unset.Format());
        Throws<ArgumentOutOfRangeException>(() => CalendarCore.AddDays(unset, 0));
        Throws<ArgumentOutOfRangeException>(() => CalendarCore.DaysBetween(first, unset));
        Throws<ArgumentOutOfRangeException>(() => CalendarCore.IsSameWeek(unset, first));
        Throws<ArgumentOutOfRangeException>(() => first.IsMonthDay(2, 29));
    }

    private static void Arithmetic()
    {
        foreach (int boundary in new[] { 7, 28, 168, 336 })
        {
            CalendarDate before = CalendarCore.FromVanillaDay(boundary);
            CalendarDate after = CalendarCore.FromVanillaDay(boundary + 1);
            Equal(after, CalendarCore.AddDays(before, 1));
            Equal(before, CalendarCore.AddDays(after, -1));
            Equal(1, CalendarCore.DaysBetween(before, after));
            Equal(-1, CalendarCore.DaysBetween(after, before));
        }

        CalendarDate first = CalendarCore.FromAbsoluteDay(0);
        CalendarDate last = CalendarCore.FromAbsoluteDay(CalendarCore.MaxAbsoluteDay);
        Equal(last.AbsoluteDay, CalendarCore.DaysBetweenLong(first, last));
        Equal(-last.AbsoluteDay, CalendarCore.DaysBetweenLong(last, first));
        Throws<OverflowException>(() => CalendarCore.DaysBetween(first, last));
        Throws<OverflowException>(() => CalendarCore.DaysBetween(last, first));
        Throws<OverflowException>(() => CalendarCore.AddDays(last, long.MaxValue));
        Throws<ArgumentOutOfRangeException>(() => CalendarCore.AddDays(first, long.MinValue));
        Throws<ArgumentOutOfRangeException>(() => CalendarCore.AddDays(first, -1));
    }

    private static void Periods()
    {
        CalendarDate date = CalendarCore.CreateDate(10, 6, 28);
        Equal((4, 24, 168, 4), (date.WeekOfMonth, date.WeekOfYear, date.DayOfYear, date.SeasonIndex));
        True(date.IsMonthDay(6, 28));
        False(CalendarCore.IsBirthday(date, 6, 1));
        True(CalendarCore.IsSameWeek(date, CalendarCore.AddDays(date, -6)));
        False(CalendarCore.IsSameWeek(date, CalendarCore.AddDays(date, -7)));
        True(CalendarCore.IsSameMonth(date, CalendarCore.CreateDate(10, 6, 1)));
        False(CalendarCore.IsSameMonth(date, CalendarCore.CreateDate(11, 6, 28)));
        True(CalendarCore.IsSameYear(date, CalendarCore.CreateDate(10, 1, 1)));
        False(CalendarCore.IsSameYear(date, CalendarCore.AddDays(date, 1)));

        Equal(0, default(CalendarDate).SeasonIndex);
        for (int season = 1; season <= 4; season++)
        {
            Equal(season, CalendarCore.FromVanillaDay((season - 1) * 42 + 1).SeasonIndex);
            Equal(season, CalendarCore.FromVanillaDay(season * 42).SeasonIndex);
        }
    }

    private static void Formatting()
    {
        CalendarDate date = CalendarCore.FromVanillaDay(1);
        Equal("第1年 1月1日 · 周一", date.FormatChinese());
        Equal("第1年 1月1日", date.FormatChinese(true));
        Equal("Year 1, Jan 1 · Mon", date.FormatEnglish());
        Equal("Year 1, Jan 1 · Mon", date.ToString());
        Equal("Y1 · Jan 1", date.FormatEnglish(true));
        Equal(date.FormatChinese(), date.Format("zh-Hans"));
        Equal(date.FormatChinese(true), date.Format("ZH_CN", true));
        Equal(date.FormatEnglish(), date.Format("fr"));
        Equal("第1年 6月21日 · 周日", CalendarCore.FromVanillaDay(161).Format("zh"));
    }
}
