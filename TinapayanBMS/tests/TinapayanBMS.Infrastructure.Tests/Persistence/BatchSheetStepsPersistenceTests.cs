using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Infrastructure.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Infrastructure.Tests.Persistence;

/// <summary>A Batch Sheet's steps after weighing: its kits recorded, QA's check-weigh, the release and the receipt.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class BatchSheetStepsPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateTime At = new(2026, 12, 5, 5, 0, 0);

    private BatchSheetRepository Sheets() => new(CreateDbContextFactory());

    [Test]
    public async Task A_sheet_goes_from_weighed_to_received_and_its_schedules_orders_are_released()
    {
        var (sheetId, orderId) = await WeighedSheetAsync();

        await RecordAllAsync(sheetId, "Dana Go");
        (await StepAsync(sheetId)).Should().Be(SheetStep.ToCheck);

        await Sheets().CheckAsync(sheetId, await VersionAsync(sheetId), "Carla Diaz", true, null, At, Cancellation);
        await Sheets().ReleaseAsync(sheetId, await VersionAsync(sheetId), "Ben Cruz", At, Cancellation);
        var released = await Sheets().ReceiveAsync(sheetId, await VersionAsync(sheetId), "Eli Tan", At, Cancellation);

        released.Should().Equal("R-1");
        var work = (await Sheets().GetAllAsync(Cancellation)).Single();
        (work.Sheet.CheckedBy, work.Sheet.ReleasedBy, work.Sheet.ReceivedBy).Should().Be(("Carla Diaz", "Ben Cruz", "Eli Tan"));
        work.Kits.Select(k => (k.GroupName, k.WeighedBy, k.Lines.Single().ActualGrams, k.Lines.Single().Lot)).Should().Equal(
            ("Dry", "Dana Go", (decimal?)1002m, "L-Dry"), ("Wet", "Dana Go", (decimal?)602m, "L-Wet"));
        (await new ProductionOrderRepository(CreateDbContextFactory()).GetAsync(orderId, Cancellation))!.Status.Should().Be(OrderStatus.Released);
    }

    [Test]
    public async Task A_failed_check_goes_back_to_its_storekeeper_and_is_checked_again()
    {
        var (sheetId, _) = await WeighedSheetAsync();
        await RecordAllAsync(sheetId, "Dana Go");

        await Sheets().CheckAsync(sheetId, await VersionAsync(sheetId), "Carla Diaz", false, "Flour 2 g over", At, Cancellation);
        (await StepAsync(sheetId)).Should().Be(SheetStep.FailedCheck);
        var release = async () => await Sheets().ReleaseAsync(sheetId, await VersionAsync(sheetId), "Ben Cruz", At, Cancellation);
        await release.Should().ThrowAsync<BusinessRuleException>();

        await RecordAllAsync(sheetId, "Dana Go");
        (await StepAsync(sheetId)).Should().Be(SheetStep.ToCheck);
        await Sheets().CheckAsync(sheetId, await VersionAsync(sheetId), "Carla Diaz", true, null, At, Cancellation);
        (await StepAsync(sheetId)).Should().Be(SheetStep.ToRelease);
    }

    [Test]
    public async Task Each_step_is_signed_by_its_role_and_never_by_whoever_weighed()
    {
        var (sheetId, _) = await WeighedSheetAsync();
        await AddStaffAsync("Fe Ramos", StaffRoles.WetStorekeeper | StaffRoles.QualityAssurance);

        var byPlanner = async () => await RecordAllAsync(sheetId, "Ana Reyes");
        (await byPlanner.Should().ThrowAsync<BusinessRuleException>()).WithMessage("Ana Reyes is not an active Storekeeper in Settings → Staff*");

        await RecordAllAsync(sheetId, "Fe Ramos");
        var selfCheck = async () => await Sheets().CheckAsync(sheetId, await VersionAsync(sheetId), "Fe Ramos", true, null, At, Cancellation);
        (await selfCheck.Should().ThrowAsync<BusinessRuleException>()).WithMessage("Fe Ramos weighed one of its kits*");
    }

    [Test]
    public async Task A_step_over_another_pcs_since_is_refused()
    {
        var (sheetId, _) = await WeighedSheetAsync();
        await RecordAllAsync(sheetId, "Dana Go");
        var opened = await VersionAsync(sheetId);
        await Sheets().CheckAsync(sheetId, opened, "Carla Diaz", true, null, At, Cancellation);

        var stale = () => Sheets().ReleaseAsync(sheetId, opened, "Ben Cruz", At, Cancellation);

        await stale.Should().ThrowAsync<SavedSinceException>();
    }

    [Test]
    public async Task A_days_checks_are_added_then_reviewed_by_qa_and_kept()
    {
        await AddBusinessStaffAsync();
        var checks = new DailyCheckRepository(CreateDbContextFactory());
        var day = new DateOnly(2026, 12, 5);

        await checks.AddAsync(new DailyCheck { Day = day, At = new TimeOnly(5, 0), Kind = DailyCheckKind.Scale, Equipment = "Scale 1", Expected = 500m, Reading = 500.2m, IsWithin = true, CheckedBy = "Ana Reyes" }, Cancellation);
        await checks.AddAsync(new DailyCheck { Day = day, At = new TimeOnly(5, 10), Kind = DailyCheckKind.Chiller, Equipment = "Chiller A", Expected = 5m, Reading = 7m, IsWithin = false, ActionTaken = "QA notified", CheckedBy = "Ben Cruz" }, Cancellation);
        var byPlanner = () => checks.ReviewAsync(day, "Ana Reyes", At, Cancellation);
        (await byPlanner.Should().ThrowAsync<BusinessRuleException>()).WithMessage("Ana Reyes is not an active QA*");

        await checks.ReviewAsync(day, "Carla Diaz", At, Cancellation);
        var late = () => checks.AddAsync(new DailyCheck { Day = day, At = new TimeOnly(9, 0), Kind = DailyCheckKind.Chiller, Equipment = "Chiller A", Reading = 4m, IsWithin = true, CheckedBy = "Ben Cruz" }, Cancellation);

        (await late.Should().ThrowAsync<BusinessRuleException>()).WithMessage("Carla Diaz reviewed the day's checks already*");
        var logged = await checks.GetDayAsync(day, Cancellation);
        logged.Checks.Select(c => c.Equipment).Should().Equal("Scale 1", "Chiller A");
        logged.Review!.ReviewedBy.Should().Be("Carla Diaz");
    }

    private async Task RecordAllAsync(int sheetId, string weighedBy)
    {
        var work = (await Sheets().GetAllAsync(Cancellation)).Single(w => w.Sheet.Id == sheetId);
        foreach (var kit in work.Kits)
        {
            var version = await VersionAsync(sheetId);
            await Sheets().RecordAsync(sheetId, version, kit.Id, weighedBy, [.. kit.Lines.Select(l => new WeighedLine(l.Id, l.Grams + 2m, $"L-{kit.GroupName}", new DateOnly(2027, 1, 31)))], Cancellation);
        }
    }

    private async Task<uint> VersionAsync(int sheetId) => (await Sheets().GetAllAsync(Cancellation)).Single(w => w.Sheet.Id == sheetId).Sheet.Version;

    private async Task<SheetStep> StepAsync(int sheetId)
    {
        var work = (await Sheets().GetAllAsync(Cancellation)).Single(w => w.Sheet.Id == sheetId);
        return SheetStepRules.StepOf(work.Sheet, work.Kits);
    }
}
