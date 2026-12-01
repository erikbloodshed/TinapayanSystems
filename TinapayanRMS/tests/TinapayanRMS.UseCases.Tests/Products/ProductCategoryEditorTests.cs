using AwesomeAssertions;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.ApplicationCore.Validators;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Tests.Common.Fixtures;
using TinapayanRMS.UseCases.Products;
using TinapayanRMS.UseCases.Settings;
using TinapayanRMS.UseCases.Tests.Fixtures;

namespace TinapayanRMS.UseCases.Tests.Products;

/// <summary>
/// A product category: added from the Products forms' picker by name, and kept by Settings' Product Categories table,
/// whose Save writes every row added, changed and removed as one transaction, refused with why.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ProductCategoryEditorTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public async Task A_category_added_by_name_comes_back_with_its_id()
    {
        var editor = CreateEditor();

        var added = await editor.AddAsync("Breads", Cancellation);

        added.Id.Should().BePositive();
        (await editor.GetAllAsync(Cancellation)).Should().ContainSingle(c => c.Id == added.Id && c.Name == "Breads");
    }

    [Test]
    public async Task One_save_adds_changes_and_deletes_together()
    {
        var editor = CreateEditor();
        var breads = await editor.AddAsync("Breads", Cancellation);
        var cakes = await editor.AddAsync("Cakes", Cancellation);

        await editor.SaveAsync(
            new LookupTableChanges<ProductCategory>(
                Added: [new ProductCategory { Name = "Pastries", LaborPercent = 40m }],
                Updated: [new ProductCategory { Id = breads.Id, Name = "Loaves", WastagePercent = 7.5m }],
                Deleted: [cakes.Id]),
            Cancellation);

        (await editor.GetAllAsync(Cancellation)).Select(c => (c.Name, c.WastagePercent, c.LaborPercent))
            .Should().Equal(("Loaves", 7.5m, null), ("Pastries", null, 40m));
    }

    [Test]
    public async Task A_category_can_take_the_name_one_deleted_in_the_same_save_had()
    {
        var editor = CreateEditor();
        var breads = await editor.AddAsync("Breads", Cancellation);

        await editor.SaveAsync(new LookupTableChanges<ProductCategory>([new ProductCategory { Name = "Breads", MarkupPercent = 25m }], [], [breads.Id]), Cancellation);

        (await editor.GetAllAsync(Cancellation)).Should().ContainSingle()
            .Which.Should().Match<ProductCategory>(c => c.Name == "Breads" && c.Id != breads.Id && c.MarkupPercent == 25m);
    }

    [Test]
    public async Task A_category_with_no_name_is_refused_before_anything_is_written()
    {
        var editor = CreateEditor();
        var changes = new LookupTableChanges<ProductCategory>([new ProductCategory { Name = "Breads" }, new ProductCategory { Name = " " }], [], []);

        editor.Invoking(e => e.EnsureValid(changes)).Should().Throw<BusinessRuleException>().WithMessage("Name is required.");
        await editor.Awaiting(e => e.SaveAsync(changes, Cancellation)).Should().ThrowAsync<BusinessRuleException>();
        (await editor.GetAllAsync(Cancellation)).Should().BeEmpty();
    }

    [Test]
    public async Task Two_categories_given_one_name_in_any_case_are_refused()
    {
        var editor = CreateEditor();
        var changes = new LookupTableChanges<ProductCategory>([new ProductCategory { Name = "Breads" }, new ProductCategory { Name = "breads " }], [], []);

        editor.Invoking(e => e.EnsureValid(changes)).Should().Throw<BusinessRuleException>().WithMessage("*already a category named 'breads'*");
        (await editor.GetAllAsync(Cancellation)).Should().BeEmpty();
    }

    [Test]
    public async Task A_name_a_stored_category_keeps_is_refused_and_nothing_is_written()
    {
        var editor = CreateEditor();
        var breads = await editor.AddAsync("Breads", Cancellation);
        var cakes = await editor.AddAsync("Cakes", Cancellation);

        await editor.Awaiting(e => e.SaveAsync(
                new LookupTableChanges<ProductCategory>([new ProductCategory { Name = "Pies" }], [new ProductCategory { Id = cakes.Id, Name = "BREADS" }], []),
                Cancellation))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("*already a category named 'BREADS'*");

        (await editor.GetAllAsync(Cancellation)).Select(c => c.Name).Should().Equal("Breads", "Cakes");
        breads.Id.Should().BePositive();
    }

    [Test]
    public async Task A_figure_refused_partway_writes_none_of_the_save()
    {
        var editor = CreateEditor();
        var breads = await editor.AddAsync("Breads", Cancellation);

        // The rename goes first, then the addition, whose wastage is out of range: the rename is rolled back with it.
        await editor.Awaiting(e => e.SaveAsync(
                new LookupTableChanges<ProductCategory>(
                    [new ProductCategory { Name = "Cakes", WastagePercent = 150m }],
                    [new ProductCategory { Id = breads.Id, Name = "Loaves" }],
                    []),
                Cancellation))
            .Should().ThrowAsync<BusinessRuleException>();

        (await editor.GetAllAsync(Cancellation)).Should().ContainSingle().Which.Name.Should().Be("Breads");
    }

    [Test]
    public async Task The_pickers_add_refuses_a_name_a_category_has_in_another_case()
    {
        var editor = CreateEditor();
        await editor.AddAsync("Breads", Cancellation);

        await editor.Awaiting(e => e.AddAsync("breads", Cancellation))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("There's already a category named 'breads'. Each category needs a name of its own.");

        (await editor.GetAllAsync(Cancellation)).Should().ContainSingle();
    }

    private ProductCategoryEditor CreateEditor() =>
        new(new ProductCategoryRepository(CreateDbContextFactory()), new ProductCategoryValidator(), CreateUnitOfWork());
}
