using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;

namespace TinapayanRMS.UseCases.SubAssemblies;

/// <inheritdoc cref="ISubAssemblyQueries"/>
public sealed class SubAssemblyQueries(
    IUnitOfWork unitOfWork,
    ISubAssemblyRepository subAssemblyRepository,
    ISubAssemblyLineRepository lineRepository,
    ISubAssemblyRoleRepository roleRepository,
    IRawMaterialRepository rawMaterialRepository,
    IRawMaterialCategoryRepository rawMaterialCategoryRepository,
    IUnitOfMeasureRepository unitOfMeasureRepository) : ISubAssemblyQueries
{
    // As of one moment (IUnitOfWork.ReadSnapshotAsync): one read after another on one connection, so a save committing while
    // they run is in none of them, where read side by side each had a moment of its own. SubAssembliesState runs it off the
    // UI thread.
    public Task<SubAssembliesCatalog> ReadCatalogAsync(CancellationToken cancellationToken) =>
        unitOfWork.ReadSnapshotAsync(
            async () => new SubAssembliesCatalog(
                await roleRepository.GetAllAsync(cancellationToken),
                await rawMaterialRepository.GetAllAsync(cancellationToken),
                await subAssemblyRepository.GetStandaloneAsync(cancellationToken),
                await subAssemblyRepository.GetStandaloneLinkedByAsync(cancellationToken),
                await subAssemblyRepository.GetMadeIngredientsBySubAssemblyAsync(cancellationToken))
            {
                UnitsOfMeasure = await unitOfMeasureRepository.GetAllAsync(cancellationToken),
            },
            cancellationToken);

    public async Task<SubAssemblyContent> ReadContentAsync(int subAssemblyId, bool isPackagingSet, CancellationToken cancellationToken) =>
        isPackagingSet
            ? new SubAssemblyContent([], await subAssemblyRepository.GetPackagingLinesAsync(subAssemblyId, cancellationToken))
            : new SubAssemblyContent(await lineRepository.GetForSubAssembliesAsync([subAssemblyId], cancellationToken), []);

    public async Task<IReadOnlyList<RawMaterialCategory>> ReadMadeCategoriesAsync(CancellationToken cancellationToken) =>
        [.. (await rawMaterialCategoryRepository.GetAllAsync(cancellationToken)).Where(c => c.Type == RawMaterialCategoryType.Made)];
}
