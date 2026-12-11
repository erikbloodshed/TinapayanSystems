using Microsoft.EntityFrameworkCore;
using TinapayanRMS.ApplicationCore.Rules;

namespace TinapayanRMS.Infrastructure.Upgrades;

/// <summary>
/// Gives every product's own sub-recipe the section name it went by before section names were stored
/// (SubRecipe.SectionName), read from its name this once (SubRecipeRules.SectionNameFromSavedName).
/// </summary>
internal static class SectionNamesUpgrade
{
    public static async Task RunAsync(TinapayanRMSDbContext dbContext, CancellationToken cancellationToken)
    {
        var owned = await dbContext.SubRecipes
            .Include(s => s.OwnerProduct)
            .Include(s => s.Role)
            .Where(s => s.OwnerProductId != null)
            .ToListAsync(cancellationToken);
        foreach (var subRecipe in owned)
        {
            subRecipe.SectionName = SubRecipeRules.SectionNameFromSavedName(subRecipe.Name, subRecipe.OwnerProduct!.Name, subRecipe.Role!.Name);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
