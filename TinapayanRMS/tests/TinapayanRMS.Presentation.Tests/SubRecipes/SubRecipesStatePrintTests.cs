using AwesomeAssertions;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Testing.Screens;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Presentation.Printing;
using TinapayanRMS.Presentation.SubRecipes;
using TinapayanRMS.Presentation.Tests.Fixtures;
using TinapayanRMS.Tests.Common.Fixtures;

namespace TinapayanRMS.Presentation.Tests.SubRecipes;

/// <summary>
/// Print on the Sub-Recipes screen: the sub-recipe as the form shows it, on its own, in the print preview, its lines
/// and the batch's total, and a draft while it has changes not saved.
/// </summary>
[NotInParallel(DatabaseCollection.C)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.C)]
public class SubRecipesStatePrintTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public Task Print_shows_the_recipe_its_lines_and_the_batch_total_as_saved() => UiThread.RunAsync(async () =>
    {
        var state = await OpenSavedSubRecipeAsync();
        TablePrintout? shown = null;
        using var handler = state.ShowPrint.RegisterHandler(interaction =>
        {
            shown = interaction.Input;
            interaction.SetOutput(System.Reactive.Unit.Default);
        });

        await state.PrintCommand.ExecuteAsync();

        shown!.Title.Should().Be("Sweet Dough");
        shown.Lines[0].Should().Be("Dough · Sub-Recipes");
        shown.SaveNote.Should().BeNull("it is as saved");
        var table = shown.Tables.Should().ContainSingle().Subject;
        table.Columns.Select(c => c.Header).Should().Equal("Ingredient", "Grams", "Absolute %", "Cost/g", "Cost");
        table.Rows.Select(r => (r[0], r[1], r[4])).Should().Equal(("Flour", "1,000.0", "50.00"), ("Sugar", "200.0", "18.00"));
        table.Total.Should().Equal("Total", "1,200.0", "", "", "68.00");
    });

    [Test]
    public Task A_change_not_saved_prints_as_a_draft() => UiThread.RunAsync(async () =>
    {
        var state = await OpenSavedSubRecipeAsync();
        var recorder = (IUndoRecorder)state;
        recorder.BeginUndoStep();
        state.Batch.Lines[0].Grams = 500m;
        recorder.EndUndoStep();

        var printout = state.PrintoutNow(DateTime.Now);

        printout.SaveNote.Should().Be(ProductPrintout.UnsavedChangesNote);
        printout.Tables[0].Rows[0][1].Should().Be("500.0", "it prints what the form shows");
    });

    /// <summary>A saved standalone sub-recipe of 1,000 g of flour at 0.05 and 200 g of sugar at 0.09, open in the form.</summary>
    private async Task<SubRecipeForm> OpenSavedSubRecipeAsync()
    {
        var roleId = await AddRoleAsync("Dough", sortOrder: 1);
        var flourId = await AddIngredientAsync("Flour", costPerGram: 0.05m);
        var sugarId = await AddIngredientAsync("Sugar", costPerGram: 0.09m);
        var subRecipeId = await new SubRecipeRepository(CreateDbContextFactory()).SaveStandaloneAsync(
            new SubRecipe { Name = "Sweet Dough", RoleId = roleId },
            [new RecipeLine(flourId, 1000m, false, null), new RecipeLine(sugarId, 200m, false, null)],
            Cancellation);

        var factory = CreateDbContextFactory();
        var state = SubRecipesViews.Create(factory, CreateUnitOfWork()).Form!;
        await state.LoadCommand.ExecuteAsync();
        state.Pick(state.View.List.Rows.Single(r => r.Id == subRecipeId));
        await Settle.UntilAsync(state, () => state.Batch.Lines.Count == 2, () => $"lines={state.Batch.Lines.Count}");
        return state;
    }
}
