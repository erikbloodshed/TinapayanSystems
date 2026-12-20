using Microsoft.EntityFrameworkCore;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.Infrastructure.Repositories;

/// <summary>Find's records: items and suppliers by name, forms by number (their supplier or department beside them).</summary>
public sealed class FindReads(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory) : IFindReads
{
    public async Task<IReadOnlyList<FindableRow>> ReadAsync(CancellationToken cancellationToken)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var suppliers = await db.Suppliers.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Name, cancellationToken);
        var departments = await db.Departments.AsNoTracking().ToDictionaryAsync(d => d.Id, d => d.Name, cancellationToken);
        List<FindableRow> rows = [];
        rows.AddRange(await db.Items.AsNoTracking()
            .Select(i => new FindableRow(FindKind.Item, i.Id, i.Name, null)).ToListAsync(cancellationToken));
        rows.AddRange(suppliers.Select(s => new FindableRow(FindKind.Supplier, s.Key, s.Value, null)));
        rows.AddRange((await db.PurchaseOrders.AsNoTracking().Where(o => o.Number != null).Select(o => new { o.Id, o.Number, o.SupplierId }).ToListAsync(cancellationToken))
            .Select(o => new FindableRow(FindKind.PurchaseOrder, o.Id, o.Number!, suppliers.GetValueOrDefault(o.SupplierId))));
        rows.AddRange((await db.MaterialTransfers.AsNoTracking().Select(t => new { t.Id, t.Number, t.DepartmentId }).ToListAsync(cancellationToken))
            .Select(t => new FindableRow(FindKind.MaterialTransfer, t.Id, t.Number, departments.GetValueOrDefault(t.DepartmentId))));
        rows.AddRange((await db.StockReturns.AsNoTracking().Select(r => new { r.Id, r.Number, r.SupplierId, r.DepartmentId }).ToListAsync(cancellationToken))
            .Select(r => new FindableRow(
                FindKind.StockReturn, r.Id, r.Number,
                r.SupplierId is { } supplier ? suppliers.GetValueOrDefault(supplier) : r.DepartmentId is { } department ? departments.GetValueOrDefault(department) : null)));
        rows.AddRange((await db.StockAdjustments.AsNoTracking().Where(a => a.Number != null).Select(a => new { a.Id, a.Number, a.Kind, a.Remarks }).ToListAsync(cancellationToken))
            .Select(a => new FindableRow(a.Kind == AdjustmentKind.Wastage ? FindKind.Wastage : FindKind.Adjustment, a.Id, a.Number!, a.Remarks)));
        rows.AddRange(await db.CountSheets.AsNoTracking().Select(c => new FindableRow(FindKind.CountSheet, c.Id, c.Number, c.Remarks)).ToListAsync(cancellationToken));
        rows.AddRange(await db.StockTransfers.AsNoTracking().Where(t => t.Number != null)
            .Select(t => new FindableRow(FindKind.Transfer, t.Id, t.Number!, t.Remarks)).ToListAsync(cancellationToken));
        return rows;
    }
}
