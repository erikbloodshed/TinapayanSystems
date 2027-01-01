using Microsoft.EntityFrameworkCore;

namespace TinapayanRMS.Infrastructure.Upgrades;

/// <summary>
/// Renames the stage stored as ResearchAndDevelopment to Innovation, on every product and on
/// Settings' New Products In, as the stage was renamed on 2026-11-09. In SQL, as
/// nothing in the app knows the stages any more (StagesToFoldersUpgrade, which runs after it).
/// </summary>
internal static class InnovationStageUpgrade
{
    public static async Task RunAsync(TinapayanRMSDbContext dbContext, CancellationToken cancellationToken)
    {
        const string former = "ResearchAndDevelopment";
        const string innovation = "Innovation";
        await dbContext.Database.ExecuteSqlAsync(
            $"UPDATE products SET stage = {innovation} WHERE stage = {former}", cancellationToken);
        await dbContext.Database.ExecuteSqlAsync(
            $"UPDATE costing_defaults SET new_product_stage = {innovation} WHERE new_product_stage = {former}", cancellationToken);
    }
}
