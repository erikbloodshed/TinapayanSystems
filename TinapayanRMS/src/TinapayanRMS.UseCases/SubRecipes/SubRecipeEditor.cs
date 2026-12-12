using FluentValidation;
using Tinapayan.Shared.Core.Rules;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Pricing.Versions;

namespace TinapayanRMS.UseCases.SubRecipes;

/// <inheritdoc cref="ISubRecipeEditor"/>
/// <param name="recipeImpact">What a Save of a recipe products link is checked with; none, and nothing is asked about.</param>
public sealed class SubRecipeEditor(
    ISubRecipeRepository subRecipeRepository,
    IValidator<SubRecipe> validator,
    VersionedSaves versionedSaves,
    SharedRecipeImpact? recipeImpact = null) : ISubRecipeEditor
{
    public void EnsureValid(string name, int? roleId)
    {
        var validation = validator.Validate(new SubRecipe { Name = name, RoleId = roleId ?? 0 });
        if (!validation.IsValid)
        {
            throw new BusinessRuleException(validation.ToString(" "));
        }
    }

    public async Task<IReadOnlyList<RecipeImpact>> CheckSaveAsync(SubRecipeSaveRequest request, CancellationToken cancellationToken)
    {
        EnsureHasLines(request);
        if (request.IsPackagingSet || request.Id == 0 || recipeImpact is null)
        {
            return [];
        }

        List<SubRecipeLine> newLines =
        [
            .. request.Lines.Select((l, i) => new SubRecipeLine
            {
                SubRecipeId = request.Id, IngredientId = l.Ingredient.Id, Ingredient = l.Ingredient, Grams = l.Grams,
                IsFormulaBase = l.IsFormulaBase, AuthoredBakersPercent = l.AuthoredBakersPercent, SortOrder = i,
            }),
        ];
        return await recipeImpact.ReadAsync(request.Id, newLines, cancellationToken);
    }

    public async Task<SubRecipeSaved> SaveAsync(SubRecipeSaveRequest request, DateTime savedAt, CancellationToken cancellationToken)
    {
        // Async, so a refusal fails the task, as CheckSaveAsync's does, rather than throwing as it's called.
        EnsureValid(request.Name, request.RoleId);
        EnsureHasLines(request);

        var subRecipe = new SubRecipe { Id = request.Id, Name = request.Name, RoleId = request.RoleId, UpdatedAt = request.SavedVersion };
        Func<CancellationToken, Task<int>> save = request.IsPackagingSet
            ? token => subRecipeRepository.SaveStandalonePackagingAsync(
                subRecipe, [.. request.PackagingLines.Select(l => (l.PackagingMaterialId, l.UnitOfMeasureId, l.QtyPerSet))], token)
            : token => subRecipeRepository.SaveStandaloneAsync(
                subRecipe, [.. request.Lines.Select(l => new RecipeLine(l.Ingredient.Id, l.Grams, l.IsFormulaBase, l.AuthoredBakersPercent))], token);

        return await versionedSaves.SaveSubRecipeAsync(request.Id, request.Name, save, savedAt, cancellationToken);
    }

    public Task DeleteAsync(int subRecipeId, CancellationToken cancellationToken) =>
        subRecipeRepository.DeleteStandaloneAsync(subRecipeId, cancellationToken);

    public Task MoveAsync(IReadOnlyCollection<SubRecipeMove> moves, IReadOnlyCollection<SavedVersionCheck> checks, CancellationToken cancellationToken) =>
        subRecipeRepository.MoveAsync(moves, checks, cancellationToken);

    public Task RenameAsync(int subRecipeId, string name, IReadOnlyCollection<SavedVersionCheck> checks, CancellationToken cancellationToken) =>
        subRecipeRepository.RenameAsync(subRecipeId, name, checks, cancellationToken);

    public Task<int> AddMadeIngredientAsync(int subRecipeId, MadeIngredientDraft made, CancellationToken cancellationToken) =>
        subRecipeRepository.AddMadeIngredientAsync(subRecipeId, made, cancellationToken);

    /// <summary>A sub-recipe is saved with at least one line of the kind its role takes.</summary>
    private static void EnsureHasLines(SubRecipeSaveRequest request)
    {
        if (request.IsPackagingSet ? request.PackagingLines.Count == 0 : request.Lines.Count == 0)
        {
            throw new BusinessRuleException(request.IsPackagingSet
                ? $"Add the packaging materials that go into {request.Name}, per set."
                : $"Add the ingredients that go into {request.Name}, in grams.");
        }
    }
}
