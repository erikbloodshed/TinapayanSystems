using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Presentation.Shared;
using TinapayanRMS.UseCases.SubAssemblies;

namespace TinapayanRMS.Presentation.SubAssemblies;

/// <summary>
/// Make In-House Ingredient, from a recipe's menu in the list or the header of the form showing it: asks for the made
/// ingredient's name, Made category and weight loss, then adds that ingredient, made from the recipe, at once. The recipe
/// stays as it is, and the products linking it are left alone. The list holds it (SubAssembliesList).
/// </summary>
internal sealed class InHouseIngredientMaker(ISubAssembliesListHost host, ISubAssemblyQueries queries, ISubAssemblyEditor editor)
{
    /// <summary>
    /// Input: Make In-House Ingredient's prompt (MadeIngredientPrompt), its name box starting with the sub-assembly's name and
    /// its Weight Loss % box at 3%. Output: the name typed, the Made category picked and the weight loss, or null if it was
    /// cancelled. The page answers it with a dialog with a picker (Prompts).
    /// </summary>
    public Interaction<ChoicePromptRequest, ChoicePromptResult?> Prompt { get; } = new();

    /// <summary>
    /// Saved at once once the prompt is answered: a new made ingredient made from <paramref name="row"/>'s recipe, in the
    /// Made category picked, with no add-ins and the weight loss typed. It shows under Dependents. A form's unsaved changes
    /// to the recipe have to be saved or undone first: the made ingredient is made from it as it's saved.
    /// </summary>
    public async Task MakeAsync(StandaloneSubAssemblyRow row)
    {
        host.ShowError(null);
        if (host.HasUnsavedChangesFor(row.Id))
        {
            host.ShowError($"Save {row.Name} first, or undo its changes: the made ingredient is made from it as it's saved.");
            return;
        }

        var categories = await queries.ReadMadeCategoriesAsync(CancellationToken.None);
        if (categories.Count == 0)
        {
            host.ShowError(MadeIngredientPrompt.NoMadeCategoryMessage);
            return;
        }

        var answer = await Prompt.Handle(MadeIngredientPrompt.RequestFor(
            "Make In-House Ingredient",
            row.Name,
            categories,
            $"A made ingredient made from {row.Name}. Weight Loss % is what the batch loses in the making: at 0 it costs per gram what the recipe does. {row.Name} stays here as it is, and its lines are still changed here.",
            RawMaterialRules.NewMadeWeightLossPercent));
        if (answer is null)
        {
            return;
        }

        var name = answer.Text.Trim();
        if (host.IsMaterialName(name))
        {
            host.ShowError(MadeIngredientPrompt.NameTakenMessage(name));
            return;
        }

        var category = categories[answer.Choice];
        var weightLoss = answer.Number ?? RawMaterialRules.NewMadeWeightLossPercent;
        await editor.AddMadeIngredientAsync(row.Id, new MadeIngredientDraft(name, category.Id, weightLoss), CancellationToken.None);

        await host.LoadAsync();
        host.ShowSuccess($"{name} was added to {category.Name}, made from {row.Name}, with {weightLoss:0.##}% weight loss.");
    }
}
