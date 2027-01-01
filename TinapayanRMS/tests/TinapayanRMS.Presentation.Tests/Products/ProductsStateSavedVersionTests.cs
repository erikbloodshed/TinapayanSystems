using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Testing.Screens;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Infrastructure.Services;
using TinapayanRMS.Presentation.Products;
using TinapayanRMS.Presentation.Shared;
using TinapayanRMS.Presentation.Tests.Fixtures;
using TinapayanRMS.Tests.Common.Fixtures;

namespace TinapayanRMS.Presentation.Tests.Products;

/// <summary>
/// Another PC on the same database saves the product this form has open. The form's Save is refused rather than write over
/// that save, what's typed stays, and there's a way back to what was saved; what this window saves itself never counts as
/// someone else's (SavedVersionRules, RecordScreenState.FollowSavedVersion).
/// </summary>
[NotInParallel(DatabaseCollection.A)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.A)]
public class ProductsStateSavedVersionTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public Task A_save_from_another_pc_refuses_the_forms_Save_each_time_and_what_is_typed_stays() => UiThread.RunAsync(async () =>
    {
        var id = await SaveProductAsync("Mamon");
        var state = await OpenedStateAsync(id);
        TypeDescription(state, "Toasted and sugared");

        await AnotherPcRenamesAsync(id, "Mamon Classic");
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().Be(SavedVersionRules.SavedSinceText("Mamon Classic"));
        state.SuccessMessage.Should().BeNull();
        state.EditingName.Should().Be("Mamon");
        state.EditingDescription.Should().Be("Toasted and sugared");
        state.History.IsDirty.Should().BeTrue();
        (await StoredAsync(id)).Should().Be(("Mamon Classic", (string?)null));

        // The refusal read the list again: that doesn't make what's on the form the copy that's saved.
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().Be(SavedVersionRules.SavedSinceText("Mamon Classic"));
        (await StoredAsync(id)).Should().Be(("Mamon Classic", (string?)null));
    });

    [Test]
    public Task A_load_leaves_what_is_typed_and_doesnt_let_it_save_over_a_save_made_since() => UiThread.RunAsync(async () =>
    {
        var id = await SaveProductAsync("Mamon");
        var state = await OpenedStateAsync(id);
        TypeDescription(state, "Toasted and sugared");

        await AnotherPcRenamesAsync(id, "Mamon Classic");
        await state.LoadCommand.ExecuteAsync();

        state.EditingName.Should().Be("Mamon");
        state.EditingDescription.Should().Be("Toasted and sugared");

        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().Be(SavedVersionRules.SavedSinceText("Mamon Classic"));
    });

    [Test]
    public Task Revert_after_a_refused_Save_shows_what_was_saved_and_the_next_Save_goes_through() => UiThread.RunAsync(async () =>
    {
        var id = await SaveProductAsync("Mamon");
        var state = await OpenedStateAsync(id);
        state.ConfirmDelete.RegisterHandler(context => context.SetOutput(true));
        TypeDescription(state, "Toasted and sugared");
        await AnotherPcRenamesAsync(id, "Mamon Classic");
        await state.SaveCommand.ExecuteAsync();

        await state.RevertCommand.ExecuteAsync();
        await ShowingAsync(state, id);

        state.ErrorMessage.Should().BeNull();
        state.EditingName.Should().Be("Mamon Classic");
        state.EditingDescription.Should().BeEmpty();
        state.History.IsDirty.Should().BeFalse();

        TypeDescription(state, "Toasted");
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        (await StoredAsync(id)).Should().Be(("Mamon Classic", "Toasted"));
    });

    [Test]
    public Task Opening_the_product_again_without_saving_shows_what_was_saved_and_the_next_Save_goes_through() => UiThread.RunAsync(async () =>
    {
        var id = await SaveProductAsync("Mamon");
        var otherId = await SaveProductAsync("Ensaymada");
        var state = await OpenedStateAsync(id);
        state.ConfirmUnsavedChanges.RegisterHandler(context => context.SetOutput(UnsavedChangesAnswer.DontSave));
        TypeDescription(state, "Toasted and sugared");
        await AnotherPcRenamesAsync(id, "Mamon Classic");
        await state.SaveCommand.ExecuteAsync();

        (await state.OpenRecordAsync(otherId)).Should().BeTrue();
        await ShowingAsync(state, otherId);
        state.ErrorMessage.Should().BeNull("what was said was about the changes discarded");
        (await state.OpenRecordAsync(id)).Should().BeTrue();
        await ShowingAsync(state, id);

        state.EditingName.Should().Be("Mamon Classic");
        state.EditingDescription.Should().BeEmpty();

        TypeDescription(state, "Toasted");
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        (await StoredAsync(id)).Should().Be(("Mamon Classic", "Toasted"));
    });

    [Test]
    public Task A_form_with_nothing_typed_takes_up_a_save_made_since_as_the_screen_loads() => UiThread.RunAsync(async () =>
    {
        var id = await SaveProductAsync("Mamon");
        var state = await OpenedStateAsync(id);

        await AnotherPcRenamesAsync(id, "Mamon Classic");
        await state.LoadCommand.ExecuteAsync();
        await Settle.UntilAsync(state, () => state.AreDetailsReady && state.EditingName == "Mamon Classic", () => $"name={state.EditingName}");

        state.History.IsDirty.Should().BeFalse();

        TypeDescription(state, "Toasted");
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        (await StoredAsync(id)).Should().Be(("Mamon Classic", "Toasted"));
    });

    [Test]
    public Task A_form_with_nothing_typed_shows_its_open_section_as_saved_since_and_a_Save_keeps_it() => UiThread.RunAsync(async () =>
    {
        var toppingId = await AddRoleAsync("Topping", isProductOwned: true);
        var flourId = await AddIngredientAsync("Flour", costPerGram: 0.05m);
        var butterId = await AddIngredientAsync("Butter", costPerGram: 0.4m);
        var (id, sectionId) = await AddProductWithSubRecipeAsync("Loaf", toppingId, [(flourId, 1000m)], weightPerPiece: 60m);
        var state = await OpenedStateAsync(id);
        state.UsageForm.IsUsageFormOpen.Should().BeTrue("a product opens on its first section");

        await AnotherPcSavesRecipeAsync(id, new RecipeDraft(
            [new NewSubRecipeDraft(toppingId, [(flourId, 1000m), (butterId, 250m)], UsageAuthoredField.WeightPerPiece, 60m) { Id = sectionId }],
            []));
        await state.LoadCommand.ExecuteAsync();

        state.UsageForm.FormLines.Select(l => (l.IngredientId, l.Grams)).Should().Equal((flourId, 1000m), (butterId, 250m));
        state.History.IsDirty.Should().BeFalse("nothing was typed");

        // Save applies the section form left open, whatever on the product was changed.
        TypeDescription(state, "Toasted");
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        (await StoredLinesAsync(sectionId)).Should().Equal((flourId, 1000m), (butterId, 250m));
    });

    [Test]
    public Task Leaving_a_section_taken_up_as_saved_since_changes_nothing() => UiThread.RunAsync(async () =>
    {
        var toppingId = await AddRoleAsync("Topping", isProductOwned: true);
        var flourId = await AddIngredientAsync("Flour", costPerGram: 0.05m);
        var (id, sectionId) = await AddProductWithSubRecipeAsync("Loaf", toppingId, [(flourId, 1000m)], weightPerPiece: 60m);
        var state = await OpenedStateAsync(id);

        await AnotherPcSavesRecipeAsync(id, new RecipeDraft(
            [new NewSubRecipeDraft(toppingId, [(flourId, 800m)], UsageAuthoredField.WeightPerPiece, 60m) { Id = sectionId }],
            []));
        await state.LoadCommand.ExecuteAsync();
        state.Recipe.PickRecipeTab(state.Recipe.PackagingTab);

        state.Recipe.UsageEdits.Single().Lines.Select(l => l.Grams).Should().Equal(800m);
        state.History.IsDirty.Should().BeFalse("looking at another tab is no edit");
        state.History.CanUndo.Should().BeFalse();
    });

    [Test]
    public Task A_form_with_nothing_typed_shows_a_linked_sections_piece_size_and_add_ins_as_saved_since() => UiThread.RunAsync(async () =>
    {
        var doughId = await AddRoleAsync("Dough");
        var flourId = await AddIngredientAsync("Flour", costPerGram: 0.05m);
        var ubeId = await AddIngredientAsync("Ube", costPerGram: 0.2m);
        var (id, linkedId) = await AddProductWithSubRecipeAsync("Loaf", doughId, [(flourId, 1000m)], weightPerPiece: 60m);
        var state = await OpenedStateAsync(id);

        await AnotherPcSavesRecipeAsync(id, new RecipeDraft(
            [], [new LinkedUsageDraft(linkedId, UsageAuthoredField.WeightPerPiece, 75m) { AddIns = [(ubeId, 50m)] }]));
        await state.LoadCommand.ExecuteAsync();

        state.UsageForm.EditingUsageWeightPerPiece.Should().Be(75m);
        state.UsageForm.FormAddIns.Select(l => (l.IngredientId, l.Grams)).Should().Equal((ubeId, 50m));

        TypeDescription(state, "Toasted");
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        await using var dbContext = CreateDbContext();
        var usage = await dbContext.ProductSubRecipeUsages.SingleAsync(u => u.ProductId == id, Cancellation);
        usage.AuthoredValue.Should().Be(75m);
        (await dbContext.UsageAddInLines.Where(l => l.UsageId == usage.Id).Select(l => l.Grams).ToListAsync(Cancellation)).Should().Equal(50m);
    });

    [Test]
    public Task A_section_taken_out_since_stays_out_of_a_form_with_nothing_typed() => UiThread.RunAsync(async () =>
    {
        var toppingId = await AddRoleAsync("Topping", sortOrder: 1, isProductOwned: true);
        var fillingId = await AddRoleAsync("Filling", sortOrder: 2, isProductOwned: true);
        var flourId = await AddIngredientAsync("Flour", costPerGram: 0.05m);
        var id = await AddProductAsync("Loaf");
        await SaveRecipeAsync(id, new RecipeDraft(
            [
                new NewSubRecipeDraft(toppingId, [(flourId, 100m)], UsageAuthoredField.Yield, 1m),
                new NewSubRecipeDraft(fillingId, [(flourId, 200m)], UsageAuthoredField.Yield, 1m),
            ],
            []));
        var keptId = await SubRecipeIdAsync(id, fillingId);
        var state = await OpenedStateAsync(id);
        state.UsageForm.EditingUsage!.RoleId.Should().Be(toppingId, "the topping's tab shows");

        await AnotherPcSavesRecipeAsync(id, new RecipeDraft(
            [new NewSubRecipeDraft(fillingId, [(flourId, 200m)], UsageAuthoredField.Yield, 1m) { Id = keptId }],
            []));
        await state.LoadCommand.ExecuteAsync();

        state.Recipe.UsageEdits.Select(u => u.RoleId).Should().Equal(fillingId);
        state.UsageForm.FormLines.Select(l => l.Grams).Should().Equal(200m);
        state.History.IsDirty.Should().BeFalse();
    });

    [Test]
    public Task The_sources_tab_takes_up_what_its_variant_saved_into_its_own_section_and_a_Save_keeps_it() => UiThread.RunAsync(async () =>
    {
        var (source, variant, sectionId, flourId, butterId) = await SourceAndVariantTabsAsync();

        await SaveButterIntoTheSectionAsync(variant, butterId);

        source.View.Show(source.View.Tabs.Holding(source.SelectedProduct!.Id)!);
        source.UsageForm.FormLines.Select(l => (l.IngredientId, l.Grams)).Should().Equal((flourId, 1000m), (butterId, 250m));
        source.History.IsDirty.Should().BeFalse("nothing was typed");

        source.UsageForm.TypeWeightPerPiece(70m);
        await source.SaveCommand.ExecuteAsync();

        source.ErrorMessage.Should().BeNull();
        (await StoredLinesAsync(sectionId)).Should().Equal((flourId, 1000m), (butterId, 250m));
    });

    [Test]
    public Task The_sources_tab_with_changes_is_refused_over_what_its_variant_saved_into_its_own_section() => UiThread.RunAsync(async () =>
    {
        var (source, variant, sectionId, flourId, butterId) = await SourceAndVariantTabsAsync();
        TypeDescription(source, "Toasted");

        await SaveButterIntoTheSectionAsync(variant, butterId);
        await source.SaveCommand.ExecuteAsync();

        source.ErrorMessage.Should().Be(SavedVersionRules.SavedSinceText("Loaf"));
        source.EditingDescription.Should().Be("Toasted", "what is typed stays");
        (await StoredLinesAsync(sectionId)).Should().Equal((flourId, 1000m), (butterId, 250m));
    });

    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public Task A_linked_ones_lines_saved_since_refuse_the_Save_that_changed_them_here(bool isApplied, bool loads) => UiThread.RunAsync(async () =>
    {
        var (state, linkedId, roleId, flourId, butterId, sugarId) = await EditingALinkedOnesLinesAsync();
        if (isApplied)
        {
            state.Recipe.PickRecipeTab(state.Recipe.PackagingTab);
        }

        await new SubRecipeRepository(CreateDbContextFactory()).SaveStandaloneAsync(
            new SubRecipe { Id = linkedId, Name = "House Dough", RoleId = roleId }, [(flourId, 1000m), (sugarId, 100m)], Cancellation);
        if (loads)
        {
            await state.LoadCommand.ExecuteAsync();
        }

        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().Be(SavedVersionRules.LinesSavedSinceText("House Dough"));
        (await StoredLinesAsync(linkedId)).Should().Equal((flourId, 1000m), (sugarId, 100m));
        state.Recipe.UsageEdits.Single().Lines.Select(l => l.Ingredient.Id).Should().Equal([flourId, butterId], "what is typed stays");

        // As often as it's pressed, the refusal's own load included.
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().Be(SavedVersionRules.LinesSavedSinceText("House Dough"));
        (await StoredLinesAsync(linkedId)).Should().Equal((flourId, 1000m), (sugarId, 100m));

        // Revert shows what was saved, and an edit made from that saves.
        await state.RevertCommand.ExecuteAsync();
        await ShowingAsync(state, state.SelectedProduct!.Id);
        await state.Recipe.EditUsageCommand.ExecuteAsync(state.Recipe.UsageEdits.Single());
        state.UsageForm.FormLines.Select(l => (l.IngredientId, l.Grams)).Should().Equal((flourId, 1000m), (sugarId, 100m));
        state.UsageForm.FormLines.Add(new IngredientLineRow { IngredientId = butterId, Grams = 250m });
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        (await StoredLinesAsync(linkedId)).Should().Equal((flourId, 1000m), (sugarId, 100m), (butterId, 250m));
    });

    [Test]
    public Task A_linked_one_renamed_since_doesnt_refuse_its_lines_changed_here() => UiThread.RunAsync(async () =>
    {
        var (state, linkedId, _, flourId, butterId, _) = await EditingALinkedOnesLinesAsync();

        await new SubRecipeRepository(CreateDbContextFactory()).RenameAsync(linkedId, "Soft Dough", [], Cancellation);
        await state.LoadCommand.ExecuteAsync();
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull("only the lines are written there, and nobody else saved those");
        (await StoredLinesAsync(linkedId)).Should().Equal((flourId, 1000m), (butterId, 250m));
    });

    [Test]
    public Task An_undo_of_lines_changed_here_shows_them_as_saved_since_and_an_edit_from_there_saves() => UiThread.RunAsync(async () =>
    {
        var (state, linkedId, roleId, flourId, butterId, sugarId) = await EditingALinkedOnesLinesAsync();
        state.Recipe.PickRecipeTab(state.Recipe.PackagingTab);
        await new SubRecipeRepository(CreateDbContextFactory()).SaveStandaloneAsync(
            new SubRecipe { Id = linkedId, Name = "House Dough", RoleId = roleId }, [(flourId, 1000m), (sugarId, 100m)], Cancellation);
        await state.LoadCommand.ExecuteAsync();

        while (state.TryUndo())
        {
        }

        state.UsageForm.FormLines.Select(l => (l.IngredientId, l.Grams)).Should().Equal((flourId, 1000m), (sugarId, 100m));
        state.History.IsDirty.Should().BeFalse("all that was typed is undone");

        state.UsageForm.FormLines.Add(new IngredientLineRow { IngredientId = butterId, Grams = 250m });
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull("it was made from the lines as saved now");
        (await StoredLinesAsync(linkedId)).Should().Equal((flourId, 1000m), (sugarId, 100m), (butterId, 250m));
    });

    [Test]
    [Arguments(true, false, true)]
    [Arguments(true, false, false)]
    [Arguments(true, true, true)]
    [Arguments(true, true, false)]
    [Arguments(false, false, true)]
    [Arguments(false, false, false)]
    [Arguments(false, true, true)]
    [Arguments(false, true, false)]
    public Task A_roles_Product_owned_changed_since_keeps_lines_changed_here_and_refuses_the_Save(bool startsOwned, bool isApplied, bool loads) => UiThread.RunAsync(async () =>
    {
        var (state, sectionId, roleId, flourId, butterId) = await OpenedOnASectionAsync(startsOwned);
        Edit(state, () => state.UsageForm.FormLines.Add(new IngredientLineRow { IngredientId = butterId, Grams = 250m }));
        if (isApplied)
        {
            state.Recipe.PickRecipeTab(state.Recipe.PackagingTab);
        }

        await SetProductOwnedAsync(roleId, !startsOwned);
        if (loads)
        {
            await state.LoadCommand.ExecuteAsync();
            var lines = isApplied
                ? state.Recipe.UsageEdits.Single().Lines.Select(l => (int?)l.Ingredient.Id)
                : state.UsageForm.FormLines.Select(l => l.IngredientId);
            lines.Should().Equal([flourId, butterId], "a load changes nothing typed");
        }

        await state.SaveCommand.ExecuteAsync();

        var refusal = SavedVersionRules.OwnershipChangedText("Loaf Topping", isOwnNow: !startsOwned);
        state.ErrorMessage.Should().Be(refusal);
        (await StoredLinesAsync(sectionId)).Should().Equal((flourId, 1000m));
        state.Recipe.UsageEdits.Single().Lines.Select(l => l.Ingredient.Id).Should().Equal([flourId, butterId], "what is typed stays");

        // As often as it's pressed, the refusal's own load included.
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().Be(refusal);

        // Revert shows it as whose it is now, and the same edit made again saves.
        await state.RevertCommand.ExecuteAsync();
        await ShowingAsync(state, state.SelectedProduct!.Id);
        state.Recipe.UsageEdits.Single().IsOwned.Should().Be(!startsOwned);
        await state.Recipe.EditUsageCommand.ExecuteAsync(state.Recipe.UsageEdits.Single());
        Edit(state, () => state.UsageForm.FormLines.Add(new IngredientLineRow { IngredientId = butterId, Grams = 250m }));
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        (await StoredLinesAsync(sectionId)).Should().Equal((flourId, 1000m), (butterId, 250m));
    });

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public Task A_roles_Product_owned_changed_since_keeps_a_piece_size_still_in_the_sections_form(bool startsOwned) => UiThread.RunAsync(async () =>
    {
        var (state, _, roleId, _, _) = await OpenedOnASectionAsync(startsOwned);
        Edit(state, () => state.UsageForm.TypeWeightPerPiece(75m));

        await SetProductOwnedAsync(roleId, !startsOwned);
        await state.LoadCommand.ExecuteAsync();

        state.UsageForm.EditingUsageWeightPerPiece.Should().Be(75m);
        state.History.IsDirty.Should().BeTrue();
    });

    [Test]
    public Task A_roles_Product_owned_unticked_since_keeps_a_name_typed_for_the_section() => UiThread.RunAsync(async () =>
    {
        var (state, _, roleId, _, _) = await OpenedOnASectionAsync(startsOwned: true);
        Edit(state, () => state.UsageForm.EditingUsageName = "Crumb");

        await SetProductOwnedAsync(roleId, false);
        await state.LoadCommand.ExecuteAsync();

        state.UsageForm.EditingUsageName.Should().Be("Crumb");
        state.UsageForm.IsFormEditingLines.Should().BeTrue("it stays as it is being edited until it is reverted");
    });

    [Test]
    public Task A_roles_Product_owned_ticked_since_keeps_add_ins_typed_for_the_linked_section() => UiThread.RunAsync(async () =>
    {
        var (state, _, roleId, _, butterId) = await OpenedOnASectionAsync(startsOwned: false);
        Edit(state, () => state.UsageForm.FormAddIns.Add(new IngredientLineRow { IngredientId = butterId, Grams = 40m }));
        state.Recipe.PickRecipeTab(state.Recipe.PackagingTab);

        await SetProductOwnedAsync(roleId, true);
        await state.LoadCommand.ExecuteAsync();

        state.Recipe.UsageEdits.Single().AddIns.Select(l => l.Ingredient.Id).Should().Equal(butterId);
    });

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public Task A_linked_section_taken_out_and_made_the_products_own_since_isnt_deleted_by_the_Save(bool loads) => UiThread.RunAsync(async () =>
    {
        var (state, sectionId, roleId, flourId, _) = await OpenedOnASectionAsync(startsOwned: false);
        await state.Recipe.RemoveUsageCommand.ExecuteAsync();

        await SetProductOwnedAsync(roleId, true);
        if (loads)
        {
            await state.LoadCommand.ExecuteAsync();
        }

        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().Be(SavedVersionRules.OwnershipChangedText("Loaf Topping", isOwnNow: true));
        (await StoredLinesAsync(sectionId)).Should().Equal([(flourId, 1000m)], "taking a linked one out never deletes it");
    });

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public Task A_roles_Product_owned_changed_since_turns_a_section_nothing_is_typed_into(bool startsOwned) => UiThread.RunAsync(async () =>
    {
        var (state, sectionId, roleId, flourId, _) = await OpenedOnASectionAsync(startsOwned);
        TypeDescription(state, "Toasted");

        await SetProductOwnedAsync(roleId, !startsOwned);
        await state.LoadCommand.ExecuteAsync();

        state.Recipe.UsageEdits.Single().IsOwned.Should().Be(!startsOwned);
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        (await StoredLinesAsync(sectionId)).Should().Equal((flourId, 1000m));
        state.Recipe.UsageEdits.Single().IsOwned.Should().Be(!startsOwned);
    });

    /// <summary>
    /// With no load since the role changed, as when it's changed on another PC, a Save that writes the recipe (another section
    /// changed) is refused for a section nothing is typed into too; its own load turns that section round, so the refusal
    /// says to press Save again, which saves what's typed, with no Revert. The user manual says so.
    /// </summary>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public Task A_roles_Product_owned_changed_with_no_load_since_refuses_one_Save_over_a_section_nothing_is_typed_into(bool startsOwned) => UiThread.RunAsync(async () =>
    {
        var doughRoleId = await AddRoleAsync("Dough", sortOrder: 1, isProductOwned: true);
        var toppingRoleId = await AddRoleAsync("Topping", sortOrder: 2, isProductOwned: startsOwned);
        var flourId = await AddIngredientAsync("Flour", costPerGram: 0.05m);
        var butterId = await AddIngredientAsync("Butter", costPerGram: 0.4m);
        var id = await AddProductAsync("Loaf");
        await SaveRecipeAsync(id, new RecipeDraft(
            [
                new NewSubRecipeDraft(doughRoleId, [(flourId, 1000m)], UsageAuthoredField.WeightPerPiece, 60m),
                new NewSubRecipeDraft(toppingRoleId, [(flourId, 100m)], UsageAuthoredField.WeightPerPiece, 5m),
            ],
            []));
        var (doughId, toppingId) = (await SubRecipeIdAsync(id, doughRoleId), await SubRecipeIdAsync(id, toppingRoleId));
        var state = await OpenedStateAsync(id);
        state.ConfirmDelete.RegisterHandler(context => context.SetOutput(true));
        await state.Recipe.EditUsageCommand.ExecuteAsync(state.Recipe.UsageEdits.Single(u => u.RoleId == doughRoleId));
        Edit(state, () => state.UsageForm.FormLines.Add(new IngredientLineRow { IngredientId = butterId, Grams = 250m }));

        await SetProductOwnedAsync(toppingRoleId, !startsOwned);
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().Be(SavedVersionRules.OwnershipShownText(new OwnershipChange(toppingId, "Loaf Topping", IsOwnNow: !startsOwned)));
        state.Recipe.UsageEdits.Single(u => u.RoleId == toppingRoleId).IsOwned.Should()
            .Be(!startsOwned, "the refusal's own load turns round a section nothing is typed into");

        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        (await StoredLinesAsync(doughId)).Should().Equal((flourId, 1000m), (butterId, 250m));
        (await StoredLinesAsync(toppingId)).Should().Equal((flourId, 100m));
    });

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public Task An_undo_of_what_was_changed_in_the_section_lets_the_next_load_show_whose_it_is_now(bool startsOwned) => UiThread.RunAsync(async () =>
    {
        var (state, _, roleId, flourId, butterId) = await OpenedOnASectionAsync(startsOwned);
        Edit(state, () => state.UsageForm.FormLines.Add(new IngredientLineRow { IngredientId = butterId, Grams = 250m }));
        await SetProductOwnedAsync(roleId, !startsOwned);
        await state.LoadCommand.ExecuteAsync();

        while (state.TryUndo())
        {
        }

        state.History.IsDirty.Should().BeFalse("all that was typed is undone");
        await state.LoadCommand.ExecuteAsync();

        state.Recipe.UsageEdits.Single().IsOwned.Should().Be(!startsOwned);
        state.UsageForm.FormLines.Select(l => l.IngredientId).Should().Equal(flourId);
    });

    [Test]
    public Task A_rename_from_the_screens_own_list_doesnt_refuse_what_is_typed() => UiThread.RunAsync(async () =>
    {
        var id = await SaveProductAsync("Mamon");
        var state = await OpenedStateAsync(id);
        TypeDescription(state, "Toasted and sugared");

        await RenameFromTheListAsync(state, id, "Mamon Tostado");
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        (await StoredAsync(id)).Should().Be(("Mamon Tostado", "Toasted and sugared"));
    });

    [Test]
    public Task A_move_from_the_screens_own_list_doesnt_refuse_what_is_typed() => UiThread.RunAsync(async () =>
    {
        var id = await SaveProductAsync("Mamon");
        var breadsId = await AddFolderAsync("Breads");
        var state = await OpenedStateAsync(id);
        TypeDescription(state, "Toasted and sugared");

        // Into a folder, then back: neither loads the screen again.
        await state.View.List.MoveCommand.ExecuteAsync(new ProductListMove([new ProductMove(id, breadsId)], []));
        (await StoredFolderAsync(id)).Should().Be(breadsId);
        await state.View.List.MoveCommand.ExecuteAsync(new ProductListMove([new ProductMove(id, null)], []));
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        (await StoredAsync(id)).Should().Be(("Mamon", "Toasted and sugared"));
        (await StoredFolderAsync(id)).Should().BeNull();
    });

    [Test]
    public Task What_is_typed_after_a_move_from_the_screens_own_list_saves() => UiThread.RunAsync(async () =>
    {
        var id = await SaveProductAsync("Mamon");
        var breadsId = await AddFolderAsync("Breads");
        var state = await OpenedStateAsync(id);

        await state.View.List.MoveCommand.ExecuteAsync(new ProductListMove([new ProductMove(id, breadsId)], []));
        await ShowingAsync(state, id);
        TypeDescription(state, "Toasted");
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        (await StoredAsync(id)).Should().Be(("Mamon", "Toasted"));
    });

    [Test]
    public Task A_rename_from_the_list_is_refused_over_a_save_from_another_pc_and_what_is_typed_stays() => UiThread.RunAsync(async () =>
    {
        var id = await SaveProductAsync("Mamon");
        var state = await OpenedStateAsync(id);
        TypeDescription(state, "Toasted and sugared");

        await AnotherPcRenamesAsync(id, "Mamon Classic");
        await RenameFromTheListAsync(state, id, "Mamon Tostado");

        state.ErrorMessage.Should().Be(SavedVersionRules.SavedSinceText("Mamon Classic"));
        state.EditingDescription.Should().Be("Toasted and sugared");
        (await StoredAsync(id)).Should().Be(("Mamon Classic", (string?)null));

        // The form's Save is refused in its turn: the refused rename took up nothing.
        state.View.List.CancelTreeName();
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().Be(SavedVersionRules.SavedSinceText("Mamon Classic"));
    });

    [Test]
    public Task A_move_from_the_list_is_refused_over_a_save_from_another_pc_and_nothing_moves() => UiThread.RunAsync(async () =>
    {
        var id = await SaveProductAsync("Mamon");
        var breadsId = await AddFolderAsync("Breads");
        var state = await OpenedStateAsync(id);
        TypeDescription(state, "Toasted and sugared");

        await AnotherPcRenamesAsync(id, "Mamon Classic");
        await state.View.List.MoveCommand.ExecuteAsync(new ProductListMove([new ProductMove(id, breadsId)], []));

        state.ErrorMessage.Should().Be(SavedVersionRules.SavedSinceText("Mamon Classic"));
        state.EditingDescription.Should().Be("Toasted and sugared");
        (await StoredFolderAsync(id)).Should().BeNull();
    });

    [Test]
    public Task What_the_list_does_elsewhere_doesnt_let_what_is_typed_over_a_save_from_another_pc() => UiThread.RunAsync(async () =>
    {
        var id = await SaveProductAsync("Mamon");
        var otherId = await SaveProductAsync("Ensaymada");
        var breadsId = await AddFolderAsync("Breads");
        var state = await OpenedStateAsync(id);
        state.ConfirmDelete.RegisterHandler(context => context.SetOutput(true));
        TypeDescription(state, "Toasted and sugared");

        await AnotherPcRenamesAsync(id, "Mamon Classic");

        // Another product moved, and a folder deleted, which reads the screen's lists again.
        await state.View.List.MoveCommand.ExecuteAsync(new ProductListMove([new ProductMove(otherId, breadsId)], []));
        state.ErrorMessage.Should().BeNull("the move is of another product, which nobody has saved");
        await state.View.List.DeleteFolderCommand.ExecuteAsync(state.View.List.ProductTree.Folder(breadsId)!);
        state.ErrorMessage.Should().BeNull();

        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().Be(SavedVersionRules.SavedSinceText("Mamon Classic"));
        (await StoredAsync(id)).Should().Be(("Mamon Classic", (string?)null));
    });

    [Test]
    public Task A_rename_with_nothing_typed_puts_what_another_pc_saved_on_the_form() => UiThread.RunAsync(async () =>
    {
        var id = await SaveProductAsync("Mamon");
        var state = await OpenedStateAsync(id);

        await AnotherPcDescribesAsync(id, "Saved on the other computer");
        await RenameFromTheListAsync(state, id, "Mamon Tostado");
        await Settle.UntilAsync(state, () => state.AreDetailsReady && state.EditingDescription == "Saved on the other computer", () => $"description={state.EditingDescription}");

        state.ErrorMessage.Should().BeNull();
        state.EditingName.Should().Be("Mamon Tostado");
        state.History.IsDirty.Should().BeFalse();

        TypeDescription(state, "Saved on this one");
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        (await StoredAsync(id)).Should().Be(("Mamon Tostado", "Saved on this one"));
    });

    [Test]
    public Task A_product_no_save_has_stamped_is_refused_over_the_first_save_from_another_pc() => UiThread.RunAsync(async () =>
    {
        var id = await SaveProductAsync("Mamon");
        await using (var dbContext = CreateDbContext())
        {
            await dbContext.Products.Where(p => p.Id == id).ExecuteUpdateAsync(s => s.SetProperty(p => p.UpdatedAt, (DateTime?)null), Cancellation);
        }

        var state = await OpenedStateAsync(id);
        TypeDescription(state, "Toasted and sugared");

        await AnotherPcRenamesAsync(id, "Mamon Classic");
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().Be(SavedVersionRules.SavedSinceText("Mamon Classic"));
        (await StoredAsync(id)).Should().Be(("Mamon Classic", (string?)null));
    });

    [Test]
    public Task What_the_screen_said_stays_while_the_product_shows_and_goes_when_another_opens() => UiThread.RunAsync(async () =>
    {
        var id = await SaveProductAsync("Mamon");
        var otherId = await SaveProductAsync("Ensaymada");
        var state = await OpenedStateAsync(id);

        ((IScreenPartHost)state).ShowError("Mamon is in use.");
        await state.LoadCommand.ExecuteAsync();
        state.ErrorMessage.Should().Be("Mamon is in use.");

        state.OpenRecord(otherId);
        await ShowingAsync(state, otherId);

        state.ErrorMessage.Should().BeNull();
    });

    [Test]
    public Task The_forms_own_saves_follow_one_another() => UiThread.RunAsync(async () =>
    {
        var id = await SaveProductAsync("Mamon");
        var state = await OpenedStateAsync(id);

        TypeDescription(state, "Toasted");
        await state.SaveCommand.ExecuteAsync();
        await ShowingAsync(state, id);
        TypeDescription(state, "Toasted and sugared");
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        (await StoredAsync(id)).Should().Be(("Mamon", "Toasted and sugared"));
    });

    /// <summary>One field typed and left, as the form brackets it in the app.</summary>
    private static void TypeDescription(ProductForm state, string description)
    {
        var recorder = (IUndoRecorder)state;
        recorder.BeginUndoStep();
        state.EditingDescription = description;
        recorder.EndUndoStep();
    }

    private static Task ShowingAsync(ProductForm state, int id) =>
        Settle.UntilAsync(state, () => state.AreDetailsReady && state.SelectedProduct?.Id == id, () => $"ready={state.AreDetailsReady}");

    private static async Task RenameFromTheListAsync(ProductForm state, int id, string name)
    {
        await state.View.List.RenameProductCommand.ExecuteAsync((ProductLeafNode)state.View.List.ProductTree.Find(id)!);
        await state.View.List.CommitTreeNameAsync(name);
    }

    private Task<int> SaveProductAsync(string name) =>
        new ProductRepository(CreateDbContextFactory()).SaveAsync(
            new Product { Name = name }, recipe: null, packagingLink: null, packagingLines: null, costing: null, Cancellation);

    /// <summary>A folder at the top of the Products list.</summary>
    private async Task<int> AddFolderAsync(string name)
    {
        var folder = new ProductFolder { Name = name };
        await new ProductFolderRepository(CreateDbContextFactory()).AddAsync(folder, Cancellation);
        return folder.Id;
    }

    private async Task<int?> StoredFolderAsync(int id)
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.Products.Where(p => p.Id == id).Select(p => p.FolderId).SingleAsync(Cancellation);
    }

    /// <summary>A save from another PC on this database: its own read of the product, its own Save.</summary>
    private async Task AnotherPcRenamesAsync(int id, string name)
    {
        var products = new ProductRepository(CreateDbContextFactory());
        var theirs = (await products.GetByIdAsync(id, Cancellation))!;
        theirs.Name = name;
        await products.SaveAsync(theirs, recipe: null, packagingLink: null, packagingLines: null, costing: null, Cancellation);
    }

    private async Task AnotherPcDescribesAsync(int id, string description)
    {
        var products = new ProductRepository(CreateDbContextFactory());
        var theirs = (await products.GetByIdAsync(id, Cancellation))!;
        theirs.Description = description;
        await products.SaveAsync(theirs, recipe: null, packagingLink: null, packagingLines: null, costing: null, Cancellation);
    }

    /// <summary>The product's recipe saved from another PC on this database, over the product as saved now.</summary>
    private async Task AnotherPcSavesRecipeAsync(int id, RecipeDraft recipe)
    {
        var products = new ProductRepository(CreateDbContextFactory());
        var theirs = (await products.GetByIdAsync(id, Cancellation))!;
        await products.SaveAsync(theirs, recipe, packagingLink: null, packagingLines: null, costing: null, Cancellation);
    }

    private async Task<IReadOnlyList<(int? IngredientId, decimal? Grams)>> StoredLinesAsync(int subRecipeId)
    {
        await using var dbContext = CreateDbContext();
        var lines = await dbContext.SubRecipeLines.Where(l => l.SubRecipeId == subRecipeId).OrderBy(l => l.SortOrder).ToListAsync(Cancellation);
        return [.. lines.Select(l => ((int?)l.IngredientId, (decimal?)l.Grams))];
    }

    /// <summary>A product with a section of its own, and its variant, each in a tab of the one window.</summary>
    private async Task<(ProductForm Source, ProductForm Variant, int SectionId, int FlourId, int ButterId)> SourceAndVariantTabsAsync()
    {
        var toppingId = await AddRoleAsync("Topping", isProductOwned: true);
        var flourId = await AddIngredientAsync("Flour", costPerGram: 0.05m);
        var butterId = await AddIngredientAsync("Butter", costPerGram: 0.4m);
        var (sourceId, sectionId) = await AddProductWithSubRecipeAsync("Loaf", toppingId, [(flourId, 1000m)], weightPerPiece: 60m);
        var variantId = await new ProductCloner(CreateDbContextFactory()).CreateVariantAsync(sourceId, "Loaf Mini", Cancellation);

        var source = await OpenedStateAsync(sourceId);
        var view = source.View;
        view.Keep(view.Tabs.Active!);
        view.OpenRecord(variantId);
        var variant = view.Form!;
        await ShowingAsync(variant, variantId);
        return (source, variant, sectionId, flourId, butterId);
    }

    private static async Task SaveButterIntoTheSectionAsync(ProductForm variant, int butterId)
    {
        variant.ConfirmDelete.RegisterHandler(context => context.SetOutput(true));
        variant.UsageForm.IsEditingLinkedUsage.Should().BeTrue("the variant links its source's section");
        variant.UsageForm.FormLines.Add(new IngredientLineRow { IngredientId = butterId, Grams = 250m });
        await variant.SaveCommand.ExecuteAsync();
        variant.ErrorMessage.Should().BeNull();
    }

    /// <summary>A product linking House Dough, with butter typed into that section's form as the form brackets it.</summary>
    private async Task<(ProductForm State, int LinkedId, int RoleId, int FlourId, int ButterId, int SugarId)> EditingALinkedOnesLinesAsync()
    {
        var roleId = await AddRoleAsync("Dough");
        var flourId = await AddIngredientAsync("Flour", costPerGram: 0.05m);
        var butterId = await AddIngredientAsync("Butter", costPerGram: 0.4m);
        var sugarId = await AddIngredientAsync("Sugar", costPerGram: 0.06m);
        var linkedId = await new SubRecipeRepository(CreateDbContextFactory()).SaveStandaloneAsync(
            new SubRecipe { Name = "House Dough", RoleId = roleId }, [(flourId, 1000m)], Cancellation);
        var id = await AddProductAsync("Loaf");
        await SaveRecipeAsync(id, new RecipeDraft([], [new LinkedUsageDraft(linkedId, UsageAuthoredField.WeightPerPiece, 60m)]));

        var state = await OpenedStateAsync(id);
        state.ConfirmDelete.RegisterHandler(context => context.SetOutput(true));
        state.UsageForm.IsEditingLinkedUsage.Should().BeTrue("a product opens on its first section");
        var recorder = (IUndoRecorder)state;
        recorder.BeginUndoStep();
        state.UsageForm.FormLines.Add(new IngredientLineRow { IngredientId = butterId, Grams = 250m });
        recorder.EndUndoStep();
        return (state, linkedId, roleId, flourId, butterId, sugarId);
    }

    /// <summary>Loaf open on its topping's section: its own, or linked from the Sub-Recipes screen, as the role has it.</summary>
    private async Task<(ProductForm State, int SectionId, int RoleId, int FlourId, int ButterId)> OpenedOnASectionAsync(bool startsOwned)
    {
        var roleId = await AddRoleAsync("Topping", isProductOwned: startsOwned);
        var flourId = await AddIngredientAsync("Flour", costPerGram: 0.05m);
        var butterId = await AddIngredientAsync("Butter", costPerGram: 0.4m);
        var (id, sectionId) = await AddProductWithSubRecipeAsync("Loaf", roleId, [(flourId, 1000m)], weightPerPiece: 60m);

        var state = await OpenedStateAsync(id);
        state.ConfirmDelete.RegisterHandler(context => context.SetOutput(true));
        state.UsageForm.IsUsageFormOpen.Should().BeTrue("a product opens on its first section");
        return (state, sectionId, roleId, flourId, butterId);
    }

    /// <summary>One edit in the form, as a field or a cell brackets it in the app.</summary>
    private static void Edit(ProductForm state, Action edit)
    {
        var recorder = (IUndoRecorder)state;
        recorder.BeginUndoStep();
        edit();
        recorder.EndUndoStep();
    }

    /// <summary>Product-owned ticked or unticked for the role in Settings.</summary>
    private Task SetProductOwnedAsync(int roleId, bool isProductOwned) =>
        new SubRecipeRoleRepository(CreateDbContextFactory()).UpdateAsync(
            new SubRecipeRole { Id = roleId, Name = "Topping", IsProductOwned = isProductOwned }, Cancellation);

    private async Task<(string Name, string? Description)> StoredAsync(int id)
    {
        await using var dbContext = CreateDbContext();
        var product = await dbContext.Products.SingleAsync(p => p.Id == id, Cancellation);
        return (product.Name, product.Description);
    }

    /// <summary>The screen with <paramref name="id"/> open on the form, its details in.</summary>
    private async Task<ProductForm> OpenedStateAsync(int id)
    {
        var state = CreateState();
        await state.LoadCommand.ExecuteAsync();
        state.OpenRecord(id);
        await ShowingAsync(state, id);
        return state;
    }

    private ProductForm CreateState()
    {
        var factory = CreateDbContextFactory();

        return ProductsViews.Create(factory, CreateUnitOfWork()).Form!;
    }
}
