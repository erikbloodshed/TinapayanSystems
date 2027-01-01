using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanSMS.Domain.Enums;
using TinapayanSMS.Infrastructure.Repositories;
using TinapayanSMS.Presentation.Settings;
using TinapayanSMS.Presentation.Shared;
using TinapayanSMS.Presentation.Tests.Fixtures;
using TinapayanSMS.Tests.Common.Fixtures;

namespace TinapayanSMS.Presentation.Tests.Settings;

/// <summary>
/// Settings' Sales and Dates page: a date format picked is saved for the business and put in use at once, every date the app draws
/// following it; opening the tab puts the business's in use.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class SalesSettingsStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public Task A_date_format_picked_is_saved_and_dates_show_in_it_at_once() => UiThread.RunAsync(async () =>
    {
        try
        {
            var state = await OpenAsync();
            var before = DateText.Of(new DateOnly(2026, 12, 8));

            await state.PickDateStyleAsync(DateStyle.MonthNameDayYear);
            var after = DateText.Of(new DateOnly(2026, 12, 8));
            var saved = await new SalesSettingsRepository(CreateDbContextFactory()).GetAsync(Cancellation);

            before.Should().Be("12/08/2026");
            (after, state.DateStyle, saved.DateStyle).Should().Be(("Dec 8, 2026", DateStyle.MonthNameDayYear, DateStyle.MonthNameDayYear));
            state.SuccessMessage.Should().StartWith("Dates now show as Dec 8, 2026.");
        }
        finally
        {
            DateText.Style = DateStyle.MonthDayYear;
        }
    });

    [Test]
    public Task Opening_the_tab_puts_the_business_date_format_in_use() => UiThread.RunAsync(async () =>
    {
        try
        {
            await new SalesSettingsRepository(CreateDbContextFactory()).SetDateStyleAsync(DateStyle.YearMonthDay, Cancellation);

            var state = await OpenAsync();

            (state.DateStyle, DateText.Of(new DateOnly(2026, 12, 8))).Should().Be((DateStyle.YearMonthDay, "2026-12-08"));
        }
        finally
        {
            DateText.Style = DateStyle.MonthDayYear;
        }
    });

    private async Task<SalesSettingsState> OpenAsync()
    {
        var state = new SalesSettingsState(new SalesSettingsRepository(CreateDbContextFactory()), new LoggerConfiguration().CreateLogger());
        await state.LoadCommand.ExecuteAsync();
        return state;
    }
}
