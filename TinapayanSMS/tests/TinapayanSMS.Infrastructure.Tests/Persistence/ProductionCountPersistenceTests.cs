using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanSMS.ApplicationCore.Rules;
using TinapayanSMS.Infrastructure.Repositories;
using TinapayanSMS.Infrastructure.Tests.Fixtures;
using TinapayanSMS.Tests.Common.Fixtures;

namespace TinapayanSMS.Infrastructure.Tests.Persistence;

/// <summary>
/// What's been made for a day's orders, as it's kept: one count for each day, product and unit, typed over as more is made,
/// and one typed over a count changed or added on another PC since it was read refused.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ProductionCountPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateOnly Wednesday = new(2026, 12, 9);

    private readonly TestClock _clock = new(new DateTime(2026, 12, 9, 5, 0, 0));

    private ProductionCountRepository CreateRepository() => new(CreateDbContextFactory(), _clock);

    [Test]
    public async Task A_count_is_added_then_typed_over_and_read_with_its_product()
    {
        var (pandesal, _, _, _) = await AddShopAsync();
        var counts = CreateRepository();

        var added = await counts.SetAsync(Wednesday, pandesal.Id, "pc", 300m, null, "Pandesal", Cancellation);
        _clock.Advance(TimeSpan.FromHours(1));
        await counts.SetAsync(Wednesday, pandesal.Id, "PC", 450m, added.Version, "Pandesal", Cancellation);

        var read = await counts.GetBetweenAsync(Wednesday, Wednesday, Cancellation);
        read.Select(c => (c.Unit, c.Produced, c.ChangedAt, c.Product?.Name)).Should().Equal(("pc", 450m, _clock.Now, "Pandesal"));
        (await counts.GetBetweenAsync(Wednesday.AddDays(1), Wednesday.AddDays(1), Cancellation)).Should().BeEmpty();
    }

    [Test]
    public async Task A_count_typed_over_one_changed_or_added_since_it_was_read_is_refused()
    {
        var (pandesal, ensaymada, _, _) = await AddShopAsync();
        var counts = CreateRepository();
        var read = await counts.SetAsync(Wednesday, pandesal.Id, "pc", 100m, null, "Pandesal", Cancellation);
        await counts.SetAsync(Wednesday, pandesal.Id, "pc", 200m, read.Version, "Pandesal", Cancellation);
        await counts.SetAsync(Wednesday, ensaymada.Id, "pc", 10m, null, "Ensaymada", Cancellation);

        var overChanged = () => counts.SetAsync(Wednesday, pandesal.Id, "pc", 150m, read.Version, "Pandesal for 12/09/2026", Cancellation);
        var overAdded = () => counts.SetAsync(Wednesday, ensaymada.Id, "pc", 12m, null, "Ensaymada", Cancellation);
        var negative = () => counts.SetAsync(Wednesday, ensaymada.Id, "pc", -1m, null, "Ensaymada", Cancellation);

        await overChanged.Should().ThrowAsync<SavedSinceException>().WithMessage("Someone else typed what's made of Pandesal for 12/09/2026 since you ran the report*");
        await overAdded.Should().ThrowAsync<SavedSinceException>();
        await negative.Should().ThrowAsync<BusinessRuleException>();
        (await counts.GetBetweenAsync(Wednesday, Wednesday, Cancellation)).Select(c => c.Produced).Should().BeEquivalentTo([200m, 10m]);
    }
}
