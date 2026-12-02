using Microsoft.EntityFrameworkCore;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Infrastructure.Queries;
using TinapayanRMS.Infrastructure.Services;

namespace TinapayanRMS.Infrastructure.Repositories;

public sealed class ProductTagRepository(IDbContextFactory<TinapayanRMSDbContext> dbContextFactory) : IProductTagRepository
{
    public Task<IReadOnlyList<ProductTag>> GetAllAsync(CancellationToken cancellationToken) =>
        dbContextFactory.QueryAsync<ProductTag>($"SELECT {Columns.Of<ProductTag>("t")} FROM product_tags t ORDER BY t.name", null, cancellationToken);

    public Task<IReadOnlyList<ProductTagLink>> GetLinksAsync(CancellationToken cancellationToken) =>
        dbContextFactory.QueryAsync<ProductTagLink>(
            $"SELECT {Columns.Of<ProductTagLink>("l")} FROM product_tag_links l ORDER BY l.product_id, l.tag_id", null, cancellationToken);

    public async Task AddAsync(ProductTag tag, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        dbContext.ProductTags.Add(tag);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(ProductTag tag, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var existing = await dbContext.ProductTags.FirstOrDefaultAsync(t => t.Id == tag.Id, cancellationToken)
            ?? throw new BusinessRuleException($"Tag {tag.Id} does not exist.");

        existing.Name = tag.Name;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.ProductTags.Where(t => t.Id == id).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task SetTagsAsync(int productId, IReadOnlyCollection<int> tagIds, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);

        var ids = tagIds.Distinct().ToList();
        var existing = await dbContext.ProductTags.Where(t => ids.Contains(t.Id)).Select(t => t.Id).ToListAsync(cancellationToken);

        await dbContext.ProductTagLinks.Where(l => l.ProductId == productId).ExecuteDeleteAsync(cancellationToken);
        dbContext.ProductTagLinks.AddRange(existing.Order().Select(tagId => new ProductTagLink { ProductId = productId, TagId = tagId }));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task AddLinksAsync(IReadOnlyCollection<int> productIds, IReadOnlyCollection<int> tagIds, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);

        var productIdList = productIds.Distinct().ToList();
        var tagIdList = tagIds.Distinct().ToList();
        var products = await dbContext.Products.Where(p => productIdList.Contains(p.Id)).Select(p => p.Id).ToListAsync(cancellationToken);
        var tags = await dbContext.ProductTags.Where(t => tagIdList.Contains(t.Id)).Select(t => t.Id).ToListAsync(cancellationToken);
        var carried = (await dbContext.ProductTagLinks
                .Where(l => productIdList.Contains(l.ProductId) && tagIdList.Contains(l.TagId))
                .Select(l => new { l.ProductId, l.TagId })
                .ToListAsync(cancellationToken))
            .Select(l => (l.ProductId, l.TagId))
            .ToHashSet();

        dbContext.ProductTagLinks.AddRange(
            from productId in products
            from tagId in tags
            where !carried.Contains((productId, tagId))
            select new ProductTagLink { ProductId = productId, TagId = tagId });
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task RemoveLinksAsync(IReadOnlyCollection<int> productIds, IReadOnlyCollection<int> tagIds, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var productIdList = productIds.Distinct().ToList();
        var tagIdList = tagIds.Distinct().ToList();
        await dbContext.ProductTagLinks
            .Where(l => productIdList.Contains(l.ProductId) && tagIdList.Contains(l.TagId))
            .ExecuteDeleteAsync(cancellationToken);
    }
}
