using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Presentation.BatchSheets;
using TinapayanBMS.Presentation.DailyChecks;
using TinapayanBMS.Presentation.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Presentation.Tests.BatchSheets;

/// <summary>
/// The Batch Sheets screen: a weighed sheet's kits recorded, check-weighed by QA (whoever weighed left out), released and
/// received, its order released with it; and the Daily Checks screen's log and review.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class BatchSheetsStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateTime Now = new(2026, 12, 5, 5, 30, 0);

    [Test]
    public Task A_sheet_is_recorded_checked_released_and_received() => UiThread.RunAsync(async () =>
    {
        var (_, orderId) = await WeighedSheetAsync();
        var state = await LoadedSheetsAsync();

        var row = state.Rows.Should().ContainSingle().Subject;
        (row.Number, row.StepText, row.MixText).Should().Be(("BS-2026-0001", "To weigh", "Pandesal Dough · batch 1 of 1"));
        state.Pick(row);
        state.Kits.Select(k => k.Pack.GroupName).Should().Equal("Dry", "Wet");
        state.Storekeepers.Should().Equal("Dana Go");

        foreach (var kit in state.Kits.ToList())
        {
            foreach (var line in kit.Lines)
            {
                line.Actual = line.Target + 1m;
                line.Lot = "L-7";
            }

            kit.WeighedBy = "Dana Go";
            await state.RecordAsync(kit);
            state.ErrorMessage.Should().BeNull();
        }

        state.SelectedSheet!.Step.Should().Be(SheetStep.ToCheck);
        state.Kits[0].Lines[0].DifferenceText.Should().Be("+1 g");
        state.Checkers.Should().Equal("Carla Diaz");
        state.CheckerToPick = "Carla Diaz";
        await state.CheckPassedCommand.ExecuteAsync();
        state.ReleaserToPick = "Ben Cruz";
        await state.ReleaseCommand.ExecuteAsync();
        state.ReceiverToPick = "Eli Tan";
        await state.ReceiveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        state.SuccessMessage.Should().Be("BS-2026-0001's kits were received: every sheet of PS-2026-0001 is back, so its orders were released (R-1).");
        state.Rows.Should().BeEmpty("To do shows no sheet that has been received");
        (await new ProductionOrderRepository(CreateDbContextFactory()).GetAsync(orderId, Cancellation))!.Status.Should().Be(OrderStatus.Released);
    });

    [Test]
    public Task A_check_before_the_kits_are_recorded_is_refused_in_the_rules_words() => UiThread.RunAsync(async () =>
    {
        await WeighedSheetAsync();
        var state = await LoadedSheetsAsync();
        state.Pick(state.Rows.Single());

        state.CheckerToPick = "Carla Diaz";
        state.CheckPassedCommand.CanExecute().Should().BeFalse("nothing is recorded, so it is still to weigh");
        state.Kits[0].WeighedBy = "Dana Go";
        await state.RecordAsync(state.Kits[0]);

        state.SelectedSheet!.Step.Should().Be(SheetStep.ToWeigh, "the Wet kit is not recorded, and the Dry kit's lines have no actual weight");
    });

    [Test]
    public Task The_daily_checks_are_added_and_reviewed() => UiThread.RunAsync(async () =>
    {
        await AddBusinessStaffAsync();
        var factory = CreateDbContextFactory();
        var state = new DailyChecksState(new DailyCheckRepository(factory), new StaffRepository(factory), new TestClock(Now), new LoggerConfiguration().CreateLogger());
        await state.LoadCommand.ExecuteAsync();

        state.Day.Should().Be(new DateOnly(2026, 12, 5));
        state.Kind = DailyCheckKind.Chiller;
        state.Equipment = "Chiller A";
        state.Expected = 5m;
        state.Reading = 8m;
        state.IsWithin = false;
        state.CheckedBy = "Ana Reyes";
        await state.AddCommand.ExecuteAsync();
        state.ErrorMessage.Should().Be("Specify what was done: QA notified, and the material labelled HOLD.");

        state.ActionTaken = "QA notified; cream on HOLD";
        await state.AddCommand.ExecuteAsync();
        state.Checks.Should().ContainSingle().Which.Should().Match<DailyCheck>(c => c.Equipment == "Chiller A" && !c.IsWithin);

        state.Reviewer = "Carla Diaz";
        await state.ReviewCommand.ExecuteAsync();

        (state.Review?.ReviewedBy, state.AddCommand.CanExecute()).Should().Be(("Carla Diaz", false));
    });

    private async Task<BatchSheetsState> LoadedSheetsAsync()
    {
        var factory = CreateDbContextFactory();
        var state = new BatchSheetsState(new BatchSheetRepository(factory), new StaffRepository(factory), new TestClock(Now), new LoggerConfiguration().CreateLogger());
        await state.LoadCommand.ExecuteAsync();
        return state;
    }
}
