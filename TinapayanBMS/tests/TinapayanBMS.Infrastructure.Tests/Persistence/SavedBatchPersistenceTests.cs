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
public class SavedBatchPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private const int SweetDough = 10, TartFilling = 20;
    private const int UbeRoll = 100, CheeseRoll = 101, PlainRoll = 102;

    private SavedBatchRepository CreateRepository() => new(CreateDbContextFactory());

    [Test]
    public async Task A_saved_batch_is_saved_with_its_products_then_updated_its_mix_kept()
    {
        var repository = CreateRepository();

        var id = await repository.SaveAsync(Batch("Rolls", UbeRoll, PlainRoll), Cancellation);
        var opened = (await repository.GetAllAsync(Cancellation)).Single();
        opened.Multiplier = 2.5m;
        opened.RmsSubAssemblyId = TartFilling;
        opened.Members = [new SavedBatchMember { RmsProductId = CheeseRoll, ProductName = "Cheese Roll" }, .. opened.Members.Where(m => m.RmsProductId != PlainRoll)];
        await repository.SaveAsync(opened, Cancellation);

        var saved = (await repository.GetAllAsync(Cancellation)).Should().ContainSingle().Subject;
        (saved.Id, saved.Name, saved.RmsSubAssemblyId, saved.MixName, saved.Multiplier).Should().Be((id, "Rolls", SweetDough, "Sweet Dough", 2.5m));
        saved.Members.Select(m => (m.RmsSubAssemblyId, m.RmsProductId, m.ProductName)).Should().Equal(
            (SweetDough, CheeseRoll, "Cheese Roll"), (SweetDough, UbeRoll, "Ube Roll"));

        opened.Name = "Stale";
        var stale = () => repository.SaveAsync(opened, Cancellation);
        await stale.Should().ThrowAsync<SavedSinceException>();
    }

    [Test]
    public async Task A_name_taken_or_a_product_another_batch_of_the_mix_holds_is_refused()
    {
        var repository = CreateRepository();
        await repository.SaveAsync(Batch("Rolls", UbeRoll), Cancellation);

        var sameName = () => repository.SaveAsync(Batch("ROLLS", PlainRoll), Cancellation);
        var sameProduct = () => repository.SaveAsync(Batch("More rolls", PlainRoll, UbeRoll), Cancellation);

        await sameName.Should().ThrowAsync<BusinessRuleException>().WithMessage("There's a batch called ROLLS already.");
        await sameProduct.Should().ThrowAsync<BusinessRuleException>().WithMessage("A product ticked is in another saved batch of Sweet Dough already.*");
        (await repository.GetAllAsync(Cancellation)).Select(b => b.Name).Should().Equal("Rolls");
    }

    [Test]
    public async Task Deleting_one_deletes_its_products_and_frees_them()
    {
        var repository = CreateRepository();
        var id = await repository.SaveAsync(Batch("Rolls", UbeRoll), Cancellation);

        await repository.DeleteAsync(id, Cancellation);
        await repository.SaveAsync(Batch("Ube rolls", UbeRoll), Cancellation);

        (await repository.GetAllAsync(Cancellation)).Select(b => (b.Name, b.Members.Count)).Should().Equal(("Ube rolls", 1));
    }

    private static SavedBatch Batch(string name, params int[] products) => new()
    {
        Name = name,
        RmsSubAssemblyId = SweetDough,
        MixName = "Sweet Dough",
        Multiplier = 1m,
        Members = [.. products.Select(p => new SavedBatchMember { RmsProductId = p, ProductName = p switch { UbeRoll => "Ube Roll", PlainRoll => "Plain Roll", _ => "Cheese Roll" } })],
    };
}
