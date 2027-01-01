using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Rules;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Infrastructure.Queries;
using TinapayanRMS.Infrastructure.Services;

namespace TinapayanRMS.Infrastructure.Repositories;

public sealed class ProductFolderRepository(IDbContextFactory<TinapayanRMSDbContext> dbContextFactory) : IProductFolderRepository
{
    public Task<IReadOnlyList<ProductFolder>> GetAllAsync(CancellationToken cancellationToken) =>
        dbContextFactory.QueryAsync<ProductFolder>(
            $"SELECT {Columns.Of<ProductFolder>("f")} FROM product_folders f ORDER BY f.name, f.id", null, cancellationToken);

    public async Task AddAsync(ProductFolder folder, CancellationToken cancellationToken)
    {
        var name = ProductFolderRules.StoredName(folder.Name);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        var folders = await dbContext.ProductFolders.AsNoTracking().ToListAsync(cancellationToken);

        if (folder.ParentId is { } parentId && folders.All(f => f.Id != parentId))
        {
            throw new BusinessRuleException("The folder to add it in no longer exists.");
        }

        await EnsureNameFreeAsync(dbContext, folders, folder.ParentId, name, exceptId: 0, cancellationToken);

        var added = new ProductFolder { Name = name, ParentId = folder.ParentId };
        dbContext.ProductFolders.Add(added);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        folder.Id = added.Id;
        folder.Name = name;
    }

    public async Task RenameAsync(int id, string name, CancellationToken cancellationToken)
    {
        name = ProductFolderRules.StoredName(name);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        var folders = await dbContext.ProductFolders.ToListAsync(cancellationToken);
        var folder = folders.FirstOrDefault(f => f.Id == id) ?? throw Missing(id);
        await EnsureNameFreeAsync(dbContext, folders, folder.ParentId, name, id, cancellationToken);

        folder.Name = name;
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task MoveAsync(ProductFolderMove move, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        var folders = await dbContext.ProductFolders.ToListAsync(cancellationToken);
        var folder = folders.FirstOrDefault(f => f.Id == move.FolderId) ?? throw Missing(move.FolderId);
        if (move.ParentId is { } parentId && folders.All(f => f.Id != parentId))
        {
            throw new BusinessRuleException(ProductFolderRules.MissingFolderMessage);
        }

        ProductFolderRules.EnsureNotInsideItself(folders, folder.Id, move.ParentId);
        if (folder.ParentId == move.ParentId)
        {
            return;
        }

        await EnsureNameFreeAsync(dbContext, folders, move.ParentId, folder.Name, folder.Id, cancellationToken);
        folder.ParentId = move.ParentId;
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        var folders = await dbContext.ProductFolders.ToListAsync(cancellationToken);
        var folder = folders.FirstOrDefault(f => f.Id == id) ?? throw Missing(id);

        // What it holds goes up a level, so each of its folders' names has to be free there.
        var children = folders.Where(f => f.ParentId == id).ToList();
        foreach (var child in children)
        {
            await EnsureNameFreeAsync(dbContext, folders, folder.ParentId, child.Name, folder.Id, cancellationToken);
        }

        // A folder in it may have its name (Breads in Breads): the unique index is checked row by row, so the folder going
        // gives up its name before the one in it takes its place.
        folder.Name = $"(deleting {Guid.NewGuid():N})";
        await dbContext.SaveChangesAsync(cancellationToken);
        foreach (var child in children)
        {
            child.ParentId = folder.ParentId;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await dbContext.Products
            .Where(p => p.FolderId == id)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.FolderId, folder.ParentId), cancellationToken);

        dbContext.ProductFolders.Remove(folder);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// Refuses <paramref name="name"/> where another folder beside it has it (the database's collation deciding, so whatever
    /// its case), before the unique index would, so the message can say where.
    /// </summary>
    private static async Task EnsureNameFreeAsync(
        TinapayanRMSDbContext dbContext,
        IReadOnlyList<ProductFolder> folders,
        int? parentId,
        string name,
        int exceptId,
        CancellationToken cancellationToken)
    {
        if (await dbContext.ProductFolders.AnyAsync(
                f => f.Id != exceptId && f.ParentId == parentId && f.Name == name, cancellationToken))
        {
            throw ProductFolderRules.NameTaken(ProductFolderRules.PathTitle(folders, parentId), name);
        }
    }

    private static BusinessRuleException Missing(int id) => new($"Folder {id} does not exist.");
}
