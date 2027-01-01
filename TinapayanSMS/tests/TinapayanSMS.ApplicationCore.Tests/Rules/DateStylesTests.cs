using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanSMS.ApplicationCore.Rules;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;

namespace TinapayanSMS.ApplicationCore.Tests.Rules;

/// <summary>
/// The date styles a business can pick: each draws December 8, 2026 its own way, with slashes whatever the PC's date
/// separator, and the same way in a date picker and an Excel cell; a style the app doesn't know is refused.
/// </summary>
public class DateStylesTests
{
    public static IEnumerable<Func<(DateStyle Style, string Shown, string Picker, string Excel)>> Styles()
    {
        yield return () => (DateStyle.MonthDayYear, "12/08/2026", "MM/dd/yyyy", "mm/dd/yyyy");
        yield return () => (DateStyle.DayMonthYear, "08/12/2026", "dd/MM/yyyy", "dd/mm/yyyy");
        yield return () => (DateStyle.YearMonthDay, "2026-12-08", "yyyy-MM-dd", "yyyy-mm-dd");
        yield return () => (DateStyle.MonthNameDayYear, "Dec 8, 2026", "MMM d, yyyy", "mmm d, yyyy");
        yield return () => (DateStyle.DayMonthNameYear, "8 Dec 2026", "d MMM yyyy", "d mmm yyyy");
        yield return () => (DateStyle.WeekdayMonthDayYear, "Tue 12/08/2026", "ddd MM/dd/yyyy", "ddd mm/dd/yyyy");
    }

    [Test]
    [MethodDataSource(nameof(Styles))]
    public async Task Each_style_shows_a_day_its_own_way((DateStyle Style, string Shown, string Picker, string Excel) expected)
    {
        var shown = DateStyles.Format(new DateOnly(2026, 12, 8), expected.Style);

        shown.Should().Be(expected.Shown);
        DateStyles.PickerFormatOf(expected.Style).Should().Be(expected.Picker);
        DateStyles.ExcelFormatOf(expected.Style).Should().Be(expected.Excel);
        DateStyles.LabelOf(expected.Style).Should().StartWith(expected.Shown);
        await Task.CompletedTask;
    }

    public static IEnumerable<Func<(DateStyle Style, string Typed)>> LooselyTyped()
    {
        yield return () => (DateStyle.MonthDayYear, "12/8/2026");
        yield return () => (DateStyle.DayMonthYear, "8/12/2026");
        yield return () => (DateStyle.YearMonthDay, "2026-12-8");
        yield return () => (DateStyle.MonthNameDayYear, "December 8, 2026");
        yield return () => (DateStyle.DayMonthNameYear, "8 December 2026");
        yield return () => (DateStyle.WeekdayMonthDayYear, "12/08/2026");
    }

    [Test]
    [MethodDataSource(nameof(LooselyTyped))]
    public async Task A_date_picker_takes_its_own_pattern_first_and_a_loosely_typed_day_in_the_styles_order((DateStyle Style, string Typed) typed)
    {
        // The weekday style's day typed without its weekday, as most will type it.
        var formats = DateStyles.PickerInputFormatsOf(typed.Style);
        var read = DateOnly.ParseExact(typed.Typed, [.. formats], System.Globalization.CultureInfo.InvariantCulture);

        formats[0].Should().Be(DateStyles.PickerFormatOf(typed.Style));
        read.Should().Be(new DateOnly(2026, 12, 8));
        await Task.CompletedTask;
    }

    [Test]
    public void The_business_first_style_is_month_day_year_and_every_style_is_offered()
    {
        new SalesSettings().DateStyle.Should().Be(DateStyle.MonthDayYear);
        DateStyles.All.Should().HaveCount(Enum.GetValues<DateStyle>().Length).And.StartWith(DateStyle.MonthDayYear);
    }

    [Test]
    public void A_style_the_app_doesnt_know_is_refused()
    {
        var unknown = () => SalesSettingsRules.EnsureValid(new SalesSettings { DateStyle = (DateStyle)99 });

        unknown.Should().Throw<BusinessRuleException>().WithMessage("That date format is not one TinapayanSMS knows.");
    }
}
