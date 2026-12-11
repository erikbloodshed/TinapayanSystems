using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Accounts;

namespace TinapayanMMS.UseCases.QuickFind;

/// <summary>A record Find opens: its address, what it's found by, what it is ("Purchase order") and what goes beside it.</summary>
public sealed record FoundRecord(string Address, string Name, string Kind, string? Group);

/// <summary>Find (Ctrl+K): every item, supplier and numbered form the signed-in user may see.</summary>
public interface IQuickFindQueries
{
    Task<IReadOnlyList<FoundRecord>> ReadAsync(CancellationToken cancellationToken);
}

/// <inheritdoc cref="IQuickFindQueries"/>
internal sealed class QuickFindQueries(IFindReads reads, ICurrentUser current) : IQuickFindQueries
{
    public async Task<IReadOnlyList<FoundRecord>> ReadAsync(CancellationToken cancellationToken)
    {
        var user = current.User;
        return [.. (await reads.ReadAsync(cancellationToken))
            .Where(r => AccessRules.CanView(user, AreaOf(r.Kind)))
            .Select(r => new FoundRecord(FormattableString.Invariant($"{AddressOf(r.Kind)}/{r.Id}"), r.Name, KindOf(r.Kind), r.Group))];
    }

    private static AccessArea AreaOf(FindKind kind) => kind switch
    {
        FindKind.Item => AccessArea.Items,
        FindKind.Supplier => AccessArea.Suppliers,
        FindKind.PurchaseOrder => AccessArea.PurchaseOrders,
        FindKind.Receipt or FindKind.SupplierReturn => AccessArea.Receiving,
        FindKind.Requisition or FindKind.Release => AccessArea.Requisitions,
        FindKind.StoresReturn => AccessArea.Returns,
        _ => AccessArea.StockControl,
    };

    // Where each opens, as the screens' addresses have it.
    private static string AddressOf(FindKind kind) => kind switch
    {
        FindKind.Item => "items",
        FindKind.Supplier => "suppliers",
        FindKind.PurchaseOrder => "purchase-orders",
        FindKind.Receipt => "receiving",
        FindKind.SupplierReturn => "receiving/returns",
        FindKind.Requisition or FindKind.Release => "requisitions",
        FindKind.StoresReturn => "returns",
        FindKind.Wastage => "stock-control/wastage",
        FindKind.Adjustment => "stock-control/adjustments",
        FindKind.CountSheet => "stock-control/counts",
        _ => "stock-control/transfers",
    };

    private static string KindOf(FindKind kind) => kind switch
    {
        FindKind.PurchaseOrder => "Purchase order",
        FindKind.Receipt => "Receiving report",
        FindKind.SupplierReturn => "Return to supplier",
        FindKind.Release => "Release",
        FindKind.StoresReturn => "Return to stores",
        FindKind.Wastage => "Wastage report",
        FindKind.CountSheet => "Count sheet",
        _ => kind.ToString(),
    };
}
