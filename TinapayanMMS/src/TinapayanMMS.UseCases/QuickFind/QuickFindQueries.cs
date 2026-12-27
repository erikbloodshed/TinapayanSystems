using System.Text.Json.Serialization;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Accounts;

namespace TinapayanMMS.UseCases.QuickFind;

/// <summary>A record Find opens: its address, what it's found by, what it is ("Purchase order") and what goes beside it.</summary>
public sealed record FoundRecord(string Address, string Name, string Kind, string? Group)
{
    /// <summary>Another name it's found by as well: a screen's on its tab, where the Menu's is another. The app's own, not the wire's.</summary>
    [JsonIgnore]
    public string? OtherName { get; init; }
}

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
        FindKind.MaterialTransfer => AccessArea.MaterialTransfers,
        FindKind.StockReturn => AccessArea.Returns,
        _ => AccessArea.StockControl,
    };

    // Where each opens, as the screens' addresses have it.
    private static string AddressOf(FindKind kind) => kind switch
    {
        FindKind.Item => "items",
        FindKind.Supplier => "suppliers",
        FindKind.PurchaseOrder => "purchase-orders",
        FindKind.MaterialTransfer => "material-transfers",
        FindKind.StockReturn => "returns",
        FindKind.Wastage => "stock-control/wastage",
        FindKind.Adjustment => "stock-control/adjustments",
        FindKind.CountSheet => "stock-control/counts",
        _ => "stock-control/transfers",
    };

    private static string KindOf(FindKind kind) => kind switch
    {
        FindKind.PurchaseOrder => "Purchase order",
        FindKind.MaterialTransfer => "Material transfer",
        FindKind.StockReturn => "Return",
        FindKind.Wastage => "Wastage report",
        FindKind.CountSheet => "Count sheet",
        _ => kind.ToString(),
    };
}
