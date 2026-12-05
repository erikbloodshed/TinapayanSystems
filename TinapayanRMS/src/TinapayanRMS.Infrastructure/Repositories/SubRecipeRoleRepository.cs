using Dapper;
using Microsoft.EntityFrameworkCore;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Infrastructure.Queries;
using TinapayanRMS.Infrastructure.Services;

namespace TinapayanRMS.Infrastructure.Repositories;

public sealed class SubRecipeRoleRepository(IDbContextFactory<TinapayanRMSDbContext> dbContextFactory) : ISubRecipeRoleRepository
{
    public Task<IReadOnlyList<SubRecipeRole>> GetAllAsync(CancellationToken cancellationToken) =>
        dbContextFactory.QueryAsync<SubRecipeRole>(
            $"SELECT {Columns.Of<SubRecipeRole>("r")} FROM sub_recipe_roles r ORDER BY r.sort_order, r.name", null, cancellationToken);

    // One command of two reads, in the order KitRepository.GetAllAsync and GetAllAsync read them.
    public async Task<RecipeLookups> GetRolesAndKitsAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var reads = await dbContext.Connection().QueryMultipleAsync(
            dbContext.Command(
                $"""
                SELECT {Columns.Of<SubRecipeRole>("r")} FROM sub_recipe_roles r ORDER BY r.sort_order, r.name;
                SELECT {Columns.Of<Kit>("k")} FROM kits k ORDER BY k.sort_order, k.name
                """,
                null,
                cancellationToken));
        return new RecipeLookups((await reads.ReadAsync<SubRecipeRole>()).AsList(), (await reads.ReadAsync<Kit>()).AsList());
    }

    public async Task AddAsync(SubRecipeRole role, CancellationToken cancellationToken)
    {
        SubRecipeRules.EnsureRoleTicksAllowed(role);

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        role.SortOrder = (await dbContext.SubRecipeRoles.MaxAsync(r => (int?)r.SortOrder, cancellationToken) ?? 0) + 1;
        dbContext.SubRecipeRoles.Add(role);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(SubRecipeRole role, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);

        var existing = await dbContext.SubRecipeRoles.FirstOrDefaultAsync(r => r.Id == role.Id, cancellationToken)
            ?? throw new BusinessRuleException($"Sub-recipe role {role.Id} does not exist.");

        // The ticks are checked against the role as stored: IsPackaging is never the caller's to change.
        SubRecipeRules.EnsureRoleTicksAllowed(new SubRecipeRole
        {
            Name = existing.Name,
            IsPackaging = existing.IsPackaging,
            IsProductOwned = role.IsProductOwned,
            CanGoIntoOtherSections = role.CanGoIntoOtherSections,
        });

        // A section in it on another's lines would have its product's next Save refused, so while there's one it goes on.
        if (existing.CanGoIntoOtherSections && !role.CanGoIntoOtherSections
            && await ProductSubRecipeUsageRepository.ProductsWithSectionLinesInRoleAsync(dbContext, existing.Id, null, cancellationToken) is [_, ..] products)
        {
            throw new BusinessRuleException(SubRecipeRules.StillGoesIntoOthersMessage(existing.Name, products));
        }

        // A composite's own sections are only in product-owned roles, so while one has a section in this role it stays one.
        if (existing.IsProductOwned && !role.IsProductOwned
            && await ProductComponentRepository.CompositesUsingRoleAsync(dbContext, existing.Id, null, cancellationToken) is [_, ..] composites)
        {
            throw new BusinessRuleException(
                $"{ProductComponentRepository.NamesHave(composites)} a {existing.Name} section, and a composite product can only have "
                + $"sections in product-owned roles. Take it out there first, then untick Product-owned.");
        }

        var oldName = existing.Name;
        var wasProductOwned = existing.IsProductOwned;
        existing.Name = role.Name;
        existing.IsProductOwned = role.IsProductOwned;
        existing.CanGoIntoOtherSections = role.CanGoIntoOtherSections;
        await dbContext.SaveChangesAsync(cancellationToken);

        if (!wasProductOwned && role.IsProductOwned)
        {
            await SubRecipeRepository.AdoptSingleUseAsync(dbContext, role.Id, cancellationToken);
        }
        else if (wasProductOwned && !role.IsProductOwned)
        {
            await SubRecipeRepository.ReleaseOwnedAsync(dbContext, role.Id, cancellationToken);
        }

        if (!string.Equals(oldName, role.Name, StringComparison.Ordinal))
        {
            // The ones products own in it are named after the role, "Cheese Roll Filling: Cheese": they take its new name.
            // Whether or not it's product-owned, since a product can unlink a section into its own in any role.
            var owned = await dbContext.SubRecipes
                .Include(s => s.OwnerProduct)
                .Where(s => s.RoleId == role.Id && s.OwnerProductId != null)
                .ToListAsync(cancellationToken);
            await SubRecipeRepository.ResyncOwnedNamesAsync(
                dbContext,
                owned,
                s => SubRecipeRules.IsNamedAfter(s.Name, s.OwnerProduct!.Name, oldName, s.SectionName)
                    ? SubRecipeRules.StandaloneNameFor(s.OwnerProduct.Name, role.Name, s.SectionName)
                    : s.Name,
                cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<int> CountOwnershipChangesAsync(int roleId, bool makeOwned, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return makeOwned
            ? await SubRecipeRepository.SingleUse(dbContext, roleId).CountAsync(cancellationToken)
            : await dbContext.SubRecipes.CountAsync(s => s.RoleId == roleId && s.OwnerProductId != null, cancellationToken);
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        // Packaging sets live in it, and nothing else can stand in for it: renaming it is fine, deleting it isn't.
        var isPackaging = await dbContext.SubRecipeRoles.AnyAsync(r => r.Id == id && r.IsPackaging, cancellationToken);
        if (isPackaging)
        {
            throw new BusinessRuleException("The Packaging role holds the packaging sets, so it can't be deleted. It can be renamed.");
        }

        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        await dbContext.SubRecipeRoles.Where(r => r.Id == id).ExecuteDeleteAsync(cancellationToken);
        Renumber(await InOrderAsync(dbContext, cancellationToken));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task ReorderAsync(IReadOnlyList<int> ids, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var roles = await InOrderAsync(dbContext, cancellationToken);

        // The ones named first, in their order (a stable sort keeps the rest as they were).
        var place = ids.Distinct().Select((id, index) => (id, index)).ToDictionary(p => p.id, p => p.index);
        Renumber([.. roles.OrderBy(r => place.TryGetValue(r.Id, out var index) ? index : int.MaxValue)]);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Every role in its order, ties by name, as the Roles tab lists them.</summary>
    private static Task<List<SubRecipeRole>> InOrderAsync(TinapayanRMSDbContext dbContext, CancellationToken cancellationToken) =>
        dbContext.SubRecipeRoles.OrderBy(r => r.SortOrder).ThenBy(r => r.Name).ToListAsync(cancellationToken);

    private static void Renumber(List<SubRecipeRole> roles)
    {
        for (var i = 0; i < roles.Count; i++)
        {
            roles[i].SortOrder = i + 1;
        }
    }
}
