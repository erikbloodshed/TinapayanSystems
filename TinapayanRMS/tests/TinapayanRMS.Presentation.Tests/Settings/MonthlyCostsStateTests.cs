using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanRMS.ApplicationCore.Validators;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Infrastructure.Services;
using TinapayanRMS.Presentation.Settings;
using TinapayanRMS.Presentation.Tests.Fixtures;
using TinapayanRMS.Tests.Common.Fixtures;
using TinapayanRMS.UseCases.Settings;

namespace TinapayanRMS.Presentation.Tests.Settings;

/// <summary>Settings' Monthly Costs page: a row a month, and the percentages the included ones come to, following what's typed.</summary>
[NotInParallel(DatabaseCollection.B)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.B)]
public class MonthlyCostsStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateOnly October = new(2026, 10, 1);
    private static readonly DateOnly November = new(2026, 11, 1);

    private MonthlyCostEditor CreateEditor() => new(new MonthlyCostRepository(CreateDbContextFactory()), CreateUnitOfWork());

    private async Task<MonthlyCostsState> LoadedStateAsync()
    {
        var factory = CreateDbContextFactory();
        await new CostingDefaultsRepository(factory).SetAsync(
            new CostingDefaults { LaborPercent = 35m, OverheadPercent = 25m, AdministrativePercent = 15m, CostBufferPercent = 10m, WastagePercent = 3m }, Cancellation);
        var defaults = new CostingDefaultsEditor(new CostingDefaultsRepository(factory), new CostingParametersValidator(), new CostRecalculator(factory));
        var state = new MonthlyCostsState(CreateEditor(), defaults, new FixedClock(), new LoggerConfiguration().CreateLogger());
        state.ConfirmDelete.RegisterHandler(context =>
        {
            Asked = context.Input;
            context.SetOutput(true);
        });
        await state.LoadCommand.ExecuteAsync();
        return state;
    }

    private string? Asked { get; set; }

    /// <summary>A row typed into the add row, as the table adds it.</summary>
    private static MonthlyCostRow Add(MonthlyCostsState state, DateOnly month, decimal? ingredients, decimal? labor, decimal? overhead, decimal? administrative)
    {
        var row = state.NewRow();
        row.Month = month;
        (row.IngredientsUsed, row.LaborCost, row.OverheadCost, row.AdministrativeCost) = (ingredients, labor, overhead, administrative);
        state.Rows.Add(row);
        return row;
    }

    [Test]
    public Task The_measured_percentages_follow_the_typing_and_leave_out_a_month_not_included_or_not_complete() => UiThread.RunAsync(async () =>
    {
        var state = await LoadedStateAsync();
        state.Measured.Should().BeNull("there is no month yet");

        var november = Add(state, November, 500_000m, 150_000m, 100_000m, 60_000m);
        Math.Round(state.Measured!.Value.Labor, 2).Should().Be(28.09m);
        state.PercentsOf(november).Should().Be(state.Measured);

        var october = Add(state, October, 500_000m, 250_000m, 100_000m, null);
        state.MeasuredMonths.Should().ContainSingle("October's administrative cost is not typed yet");
        state.PercentsOf(october).Should().BeNull();

        october.AdministrativeCost = 60_000m;
        Math.Round(state.Measured!.Value.Labor, 2).Should().Be(37.45m, "400,000 over both months");

        october.IsIncluded = false;
        Math.Round(state.Measured!.Value.Labor, 2).Should().Be(28.09m);
        Math.Round(state.PercentsOf(october)!.Value.Labor, 2).Should().Be(46.82m, "its own still shows");
    });

    [Test]
    public Task A_save_keeps_the_months_the_latest_first_and_changes_no_costing() => UiThread.RunAsync(async () =>
    {
        var state = await LoadedStateAsync();
        Add(state, October, 400_000m, 1m, 2m, 3m);
        Add(state, November, 500_000m, 150_000m, 100_000m, 60_000m);

        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        state.SuccessMessage.Should().Be("Monthly costs saved.");
        state.HasUnsavedChanges.Should().BeFalse();
        state.Rows.Select(r => r.Month).Should().Equal(November, October);
        var defaults = await new CostingDefaultsRepository(CreateDbContextFactory()).GetAsync(Cancellation);
        (defaults.LaborPercent, defaults.OverheadPercent, defaults.AdministrativePercent).Should().Be((35m, 25m, 15m));
    });

    [Test]
    public Task A_row_with_amounts_and_no_month_is_refused_and_one_removed_is_asked_about_by_its_month() => UiThread.RunAsync(async () =>
    {
        await CreateEditor().SaveAsync(
            new([new MonthlyCost { Month = November, IngredientsUsed = 1m, LaborCost = 1m, OverheadCost = 1m, AdministrativeCost = 1m }], [], []), Cancellation);
        var state = await LoadedStateAsync();
        var row = state.NewRow();
        row.LaborCost = 5m;
        state.Rows.Add(row);

        await state.SaveCommand.ExecuteAsync();
        state.ErrorMessage.Should().Be("Month is required.");

        state.SelectedRow = row;
        await state.RemoveCommand.ExecuteAsync();
        state.SelectedRow = state.Rows.Single();
        await state.RemoveCommand.ExecuteAsync();
        await state.SaveCommand.ExecuteAsync();

        Asked.Should().Be("Delete the costs of 'Nov 2026'? This cannot be undone.");
        (await CreateEditor().GetAllAsync(Cancellation)).Should().BeEmpty();
    });

    [Test]
    public Task The_picker_offers_this_month_and_those_before_it_and_an_older_one_stored() => UiThread.RunAsync(async () =>
    {
        await CreateEditor().SaveAsync(new([new MonthlyCost { Month = new(2020, 3, 1), IsIncluded = false }], [], []), Cancellation);

        var state = await LoadedStateAsync();

        state.MonthChoices[0].Should().Be(new DateOnly(2027, 1, 1));
        state.MonthChoices.Should().HaveCount(37).And.BeInDescendingOrder();
        state.MonthChoices[^1].Should().Be(new DateOnly(2020, 3, 1));
    });

    /// <summary>January 2, 2027, at noon, whatever the PC's time zone.</summary>
    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2027, 1, 2, 12, 0, 0, TimeSpan.Zero);

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
