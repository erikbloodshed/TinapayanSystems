using AwesomeAssertions;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.ApplicationCore.Validators;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Tests.Common.Fixtures;
using TinapayanRMS.UseCases.RawMaterials;
using TinapayanRMS.UseCases.Settings;
using TinapayanRMS.UseCases.Tests.Fixtures;

namespace TinapayanRMS.UseCases.Tests.RawMaterials;

/// <summary>
/// What the Raw Materials screen does to a category (added with its kind, renamed keeping it, refused with why), and
/// Settings' Material Categories table's one Save.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class RawMaterialCategoryEditorTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public async Task A_category_added_comes_back_with_its_id_and_kind()
    {
        var added = await CreateEditor().AddAsync("In-House", RawMaterialCategoryType.Made, Cancellation);

        added.Id.Should().BePositive();
        (await Repository().GetAllAsync(Cancellation)).Should().ContainSingle(c => c.Id == added.Id && c.Name == "In-House" && c.Type == RawMaterialCategoryType.Made);
    }

    [Test]
    public async Task A_name_the_categories_cannot_take_is_refused_before_anything_is_written()
    {
        var editor = CreateEditor();

        editor.Invoking(e => e.EnsureValid("", RawMaterialCategoryType.Ingredient)).Should().Throw<BusinessRuleException>().WithMessage("Name is required.");
        await editor.Awaiting(e => e.AddAsync("", RawMaterialCategoryType.Ingredient, Cancellation)).Should().ThrowAsync<BusinessRuleException>();
        (await Repository().GetAllAsync(Cancellation)).Should().BeEmpty();
    }

    [Test]
    public async Task A_rename_keeps_the_categorys_kind()
    {
        var editor = CreateEditor();
        var added = await editor.AddAsync("Boxes", RawMaterialCategoryType.Packaging, Cancellation);

        await editor.RenameAsync(added, "Cake Boxes", Cancellation);

        (await Repository().GetAllAsync(Cancellation)).Single(c => c.Id == added.Id)
            .Should().Match<RawMaterialCategory>(c => c.Name == "Cake Boxes" && c.Type == RawMaterialCategoryType.Packaging);
    }

    [Test]
    public async Task Settings_one_save_adds_changes_and_deletes_together()
    {
        var editor = CreateEditor();
        var boxes = await editor.AddAsync("Boxes", RawMaterialCategoryType.Ingredient, Cancellation);
        var spare = await editor.AddAsync("Spare", RawMaterialCategoryType.Ingredient, Cancellation);

        await editor.SaveAsync(
            new LookupTableChanges<RawMaterialCategory>(
                [new RawMaterialCategory { Name = "In-House", Type = RawMaterialCategoryType.Made }],
                [new RawMaterialCategory { Id = boxes.Id, Name = "Cake Boxes", Type = RawMaterialCategoryType.Packaging }],
                [spare.Id]),
            Cancellation);

        (await editor.GetAllAsync(Cancellation)).Select(c => (c.Name, c.Type))
            .Should().Equal(("Cake Boxes", RawMaterialCategoryType.Packaging), ("In-House", RawMaterialCategoryType.Made));
    }

    [Test]
    public async Task Settings_a_type_its_materials_dont_fit_refuses_the_whole_save()
    {
        var editor = CreateEditor();
        await AddIngredientAsync("Flour");
        var ingredients = (await editor.GetAllAsync(Cancellation)).Single(c => c.Name == "Ingredients");

        await editor.Awaiting(e => e.SaveAsync(
                new LookupTableChanges<RawMaterialCategory>(
                    [new RawMaterialCategory { Name = "Boxes", Type = RawMaterialCategoryType.Packaging }],
                    [new RawMaterialCategory { Id = ingredients.Id, Name = "Ingredients", Type = RawMaterialCategoryType.Packaging }],
                    []),
                Cancellation))
            .Should().ThrowAsync<BusinessRuleException>();

        (await editor.GetAllAsync(Cancellation)).Should().ContainSingle()
            .Which.Type.Should().Be(RawMaterialCategoryType.Ingredient, "nothing of the save is written, the addition included");
    }

    [Test]
    public async Task An_add_or_rename_refuses_a_name_a_category_of_any_type_has_in_another_case()
    {
        var editor = CreateEditor();
        await editor.AddAsync("Flour", RawMaterialCategoryType.Ingredient, Cancellation);
        var boxes = await editor.AddAsync("Boxes", RawMaterialCategoryType.Packaging, Cancellation);

        // The packaging material's picker doesn't list the ingredient category, so a name typed there reaches the add.
        await editor.Awaiting(e => e.AddAsync("flour", RawMaterialCategoryType.Packaging, Cancellation)).Should().ThrowAsync<BusinessRuleException>();
        await editor.Awaiting(e => e.RenameAsync(boxes, "FLOUR", Cancellation)).Should().ThrowAsync<BusinessRuleException>();

        await editor.RenameAsync(boxes, "BOXES", Cancellation);
        (await editor.GetAllAsync(Cancellation)).Select(c => c.Name).Should().BeEquivalentTo(["BOXES", "Flour"], "its own name in another case is no clash");
    }

    private RawMaterialCategoryRepository Repository() => new(CreateDbContextFactory());

    private RawMaterialCategoryEditor CreateEditor() => new(Repository(), new RawMaterialCategoryValidator(), CreateUnitOfWork());
}
