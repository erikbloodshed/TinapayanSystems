using Microsoft.EntityFrameworkCore;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.Infrastructure.Repositories;

/// <summary>Find's records: items by name (their code beside them), suppliers by name, forms by number (their supplier or department beside them).</summary>
public sealed class FindReads(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory) : IFindReads
{
    public async Task<IReadOnlyList<FindableRow>> ReadAsync(CancellationToken cancellationToken)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var suppliers = await db.Suppliers.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Name, cancellationToken);
        var departments = await db.Departments.AsNoTracking().ToDictionaryAsync(d => d.Id, d => d.Name, cancellationToken);
        List<FindableRow> rows = [];
        rows.AddRange((await db.Items.AsNoTracking().Select(i => new { i.Id, i.Name, i.Code }).ToListAsync(cancellationToken))
            .Select(i => new FindableRow(FindKind.Item, i.Id, i.Name, i.Code)));
        rows.AddRange(suppliers.Select(s => new FindableRow(FindKind.Supplier, s.Key, s.Value, null)));
        rows.AddRange((await db.PurchaseOrders.AsNoTracking().Where(o => o.Number != null).Select(o => new { o.Id, o.Number, o.SupplierId }).ToListAsync(cancellationToken))
            .Select(o => new FindableRow(FindKind.PurchaseOrder, o.Id, o.Number!, suppliers.GetValueOrDefault(o.SupplierId))));
        rows.AddRange((await db.Receipts.AsNoTracking().Where(r => r.Number != null && r.PurchaseOrderId != null)
                .Select(r => new { OrderId = r.PurchaseOrderId!.Value, r.Number, r.SupplierId }).ToListAsync(cancellationToken))
            .Select(r => new FindableRow(FindKind.Receipt, r.OrderId, r.Number!, suppliers.GetValueOrDefault(r.SupplierId))));
        rows.AddRange((await db.SupplierReturns.AsNoTracking().Where(r => r.Number != null && r.PurchaseOrderId != null)
                .Select(r => new { OrderId = r.PurchaseOrderId!.Value, r.Number, r.SupplierId }).ToListAsync(cancellationToken))
            .Select(r => new FindableRow(FindKind.SupplierReturn, r.OrderId, r.Number!, suppliers.GetValueOrDefault(r.SupplierId))));
        rows.AddRange((await db.Requisitions.AsNoTracking().Where(r => r.Number != null).Select(r => new { r.Id, r.Number, r.DepartmentId }).ToListAsync(cancellationToken))
            .Select(r => new FindableRow(FindKind.Requisition, r.Id, r.Number!, departments.GetValueOrDefault(r.DepartmentId))));
        rows.AddRange((await db.Releases.AsNoTracking().Select(r => new { r.RequisitionId, r.Number, r.DepartmentId }).ToListAsync(cancellationToken))
            .Select(r => new FindableRow(FindKind.Release, r.RequisitionId, r.Number, departments.GetValueOrDefault(r.DepartmentId))));
        rows.AddRange((await db.StoresReturns.AsNoTracking().Where(r => r.Number != null).Select(r => new { r.Id, r.Number, r.DepartmentId }).ToListAsync(cancellationToken))
            .Select(r => new FindableRow(FindKind.StoresReturn, r.Id, r.Number!, departments.GetValueOrDefault(r.DepartmentId))));
        rows.AddRange((await db.StockAdjustments.AsNoTracking().Where(a => a.Number != null).Select(a => new { a.Id, a.Number, a.Kind, a.Remarks }).ToListAsync(cancellationToken))
            .Select(a => new FindableRow(a.Kind == AdjustmentKind.Wastage ? FindKind.Wastage : FindKind.Adjustment, a.Id, a.Number!, a.Remarks)));
        rows.AddRange(await db.CountSheets.AsNoTracking().Select(c => new FindableRow(FindKind.CountSheet, c.Id, c.Number, c.Remarks)).ToListAsync(cancellationToken));
        rows.AddRange(await db.StockTransfers.AsNoTracking().Where(t => t.Number != null)
            .Select(t => new FindableRow(FindKind.Transfer, t.Id, t.Number!, t.Remarks)).ToListAsync(cancellationToken));
        return rows;
    }
}
