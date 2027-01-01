namespace TinapayanSMS.Domain.Enums;

/// <summary>
/// How the app shows a date, for the whole business (Settings → Sales and Dates). Each style's patterns are DateStyles'; December 8,
/// 2026 is shown as each one's example.
/// </summary>
public enum DateStyle
{
    /// <summary>12/08/2026: month, day, year.</summary>
    MonthDayYear,

    /// <summary>08/12/2026: day, month, year.</summary>
    DayMonthYear,

    /// <summary>2026-12-08: year, month, day.</summary>
    YearMonthDay,

    /// <summary>Dec 8, 2026.</summary>
    MonthNameDayYear,

    /// <summary>8 Dec 2026.</summary>
    DayMonthNameYear,

    /// <summary>Tue 12/08/2026: the weekday, then month, day, year.</summary>
    WeekdayMonthDayYear,
}
