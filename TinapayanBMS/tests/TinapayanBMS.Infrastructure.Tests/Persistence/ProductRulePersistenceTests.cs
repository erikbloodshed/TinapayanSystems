using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Infrastructure.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Infrastructure.Tests.Persistence;

[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ProductRulePersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private ProductRuleRepository CreateRepository() => new(CreateDbContextFactory());

    [Test]
    public async Task A_rule_is_made_then_updated()
    {
        var repository = CreateRepository();

        await repository.SaveAsync(new ProductRule { RmsProductId = 7, CachedName = "Cream Puff", IsHighRisk = true, MaxPerDay = 100m, HoldingTemperature = " 0–5 °C " }, null, Cancellation);
        var opened = (await repository.GetAllAsync(Cancellation)).Single();
        await repository.SaveAsync(new ProductRule { RmsProductId = 7, CachedName = "Cream Puff", MinimumNoticeHours = 48 }, opened.Version, Cancellation);

        var saved = (await repository.GetAllAsync(Cancellation)).Should().ContainSingle().Subject;
        opened.HoldingTemperature.Should().Be("0–5 °C");
        (saved.MinimumNoticeHours, saved.IsHighRisk, saved.MaxPerDay).Should().Be((48, false, null));
        saved.Version.Should().NotBe(opened.Version);
    }

    [Test]
    public async Task A_save_over_a_rule_saved_or_made_since_the_form_opened_is_refused()
    {
        var repository = CreateRepository();
        await repository.SaveAsync(new ProductRule { RmsProductId = 7, CachedName = "Cream Puff" }, null, Cancellation);
        var opened = (await repository.GetAllAsync(Cancellation)).Single();
        await repository.SaveAsync(new ProductRule { RmsProductId = 7, CachedName = "Cream Puff", MinimumNoticeHours = 24 }, opened.Version, Cancellation);

        var stale = () => repository.SaveAsync(new ProductRule { RmsProductId = 7, CachedName = "Cream Puff", MinimumNoticeHours = 12 }, opened.Version, Cancellation);
        var madeSince = () => repository.SaveAsync(new ProductRule { RmsProductId = 7, CachedName = "Cream Puff", MinimumNoticeHours = 6 }, null, Cancellation);

        (await stale.Should().ThrowAsync<SavedSinceException>()).WithMessage(SavedVersionRules.SavedSinceText("Cream Puff"));
        await madeSince.Should().ThrowAsync<SavedSinceException>();
        (await repository.GetAllAsync(Cancellation)).Single().MinimumNoticeHours.Should().Be(24);
    }
}
