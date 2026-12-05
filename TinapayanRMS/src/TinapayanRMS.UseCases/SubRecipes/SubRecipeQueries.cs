using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;

namespace TinapayanRMS.UseCases.SubRecipes;

/// <inheritdoc cref="ISubRecipeQueries"/>
public sealed class SubRecipeQueries(
    IUnitOfWork unitOfWork,
    ISubRecipeRepository subRecipeRepository,
    ISubRecipeLineRepository lineRepository,
    ISubRecipeRoleRepository roleRepository,
    IRawMaterialRepository rawMaterialRepository,
    IRawMaterialCategoryRepository rawMaterialCategoryRepository,
    IUnitOfMeasureRepository unitOfMeasureRepository) : ISubRecipeQueries
{
    // As of one moment (IUnitOfWork.ReadSnapshotAsync): one read after another on one connection, so a save committing while
    // they run is in none of them, where read side by side each had a moment of its own. SubRecipesState runs it off the
    // UI thread.
    public Task<SubRecipesCatalog> ReadCatalogAsync(CancellationToken cancellationToken) =>
        unitOfWork.ReadSnapshotAsync(
            async () =>
            {
                var lookups = await roleRepository.GetRolesAndKitsAsync(cancellationToken);
                return new SubRecipesCatalog(
                    lookups.Roles,
                    await rawMaterialRepository.GetAllAsync(cancellationToken),
                    await subRecipeRepository.GetStandaloneAsync(cancellationToken),
                    await subRecipeRepository.GetStandaloneLinkedByAsync(cancellationToken),
                    await subRecipeRepository.GetMadeIngredientsBySubRecipeAsync(cancellationToken))
                {
                    UnitsOfMeasure = await unitOfMeasureRepository.GetAllAsync(cancellationToken),
                    Kits = lookups.Kits,
                };
            },
            cancellationToken);

    public async Task<SubRecipeContent> ReadContentAsync(int subRecipeId, bool isPackagingSet, CancellationToken cancellationToken) =>
        isPackagingSet
            ? new SubRecipeContent([], await subRecipeRepository.GetPackagingLinesAsync(subRecipeId, cancellationToken))
            : new SubRecipeContent(await lineRepository.GetForSubRecipesAsync([subRecipeId], cancellationToken), []);

    public async Task<IReadOnlyList<RawMaterialCategory>> ReadMadeCategoriesAsync(CancellationToken cancellationToken) =>
        [.. (await rawMaterialCategoryRepository.GetAllAsync(cancellationToken)).Where(c => c.Type == RawMaterialCategoryType.Made)];
}
