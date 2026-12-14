using AwesomeAssertions;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;
using TinapayanSMS.Infrastructure.Repositories;
using TinapayanSMS.Infrastructure.Tests.Fixtures;
using TinapayanSMS.Tests.Common.Fixtures;

namespace TinapayanSMS.Infrastructure.Tests.Persistence;

/// <summary>
/// Settings → Sales and Dates: no row reads as the law's rates and 12/08/2026 dates; the date style is saved on its own, and the
/// rates' save leaves it as it was.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class SalesSettingsPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private SalesSettingsRepository CreateRepository() => new(CreateDbContextFactory());

    [Test]
    public async Task Before_anything_is_saved_dates_are_month_day_year()
    {
        var settings = await CreateRepository().GetAsync(Cancellation);

        (settings.VatPercent, settings.ScPwdDiscountPercent, settings.DateStyle).Should().Be((12m, 20m, DateStyle.MonthDayYear));
    }

    [Test]
    public async Task The_date_style_is_saved_on_its_own_and_the_rates_save_leaves_it()
    {
        var repository = CreateRepository();

        await repository.SetDateStyleAsync(DateStyle.DayMonthNameYear, Cancellation);
        var picked = await repository.GetAsync(Cancellation);
        await repository.SetAsync(new SalesSettings { VatPercent = 10m, ScPwdDiscountPercent = 20m }, Cancellation);
        var afterRates = await repository.GetAsync(Cancellation);

        (picked.VatPercent, picked.DateStyle).Should().Be((12m, DateStyle.DayMonthNameYear));
        (afterRates.VatPercent, afterRates.DateStyle).Should().Be((10m, DateStyle.DayMonthNameYear));
    }
}
