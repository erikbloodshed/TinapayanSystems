using System.Globalization;
using TinapayanSMS.ApplicationCore.Interfaces;
using TinapayanSMS.Domain.Enums;
using TinapayanSMS.Presentation.Trees;

namespace TinapayanSMS.Presentation.SalesOrders;

/// <summary>Which orders the Sales Orders list shows.</summary>
public enum SalesOrderShow
{
    /// <summary>Drafts and confirmed orders: those still to be handed over.</summary>
    Open,
    Drafts,
    Confirmed,
    Completed,
    Cancelled,
    All,
}

/// <summary>
/// The Sales Orders view's list: the orders in a folder for each day they were taken, the newest first, filtered by Show
/// and by a search over their numbers and customers.
/// </summary>
public sealed class SalesOrdersList(IFolderedListHost<SalesOrderSummary> host)
    : FolderedRecordList<SalesOrderSummary>(host, o => o.Id, o => o.Number ?? SalesOrderText.Draft, NoteOf, "New Sales Order")
{
    public static IReadOnlyList<Choice<SalesOrderShow>> ShowChoices { get; } =
    [
        new(SalesOrderShow.Open, "Open"),
        new(SalesOrderShow.Drafts, "Drafts"),
        new(SalesOrderShow.Confirmed, "Confirmed"),
        new(SalesOrderShow.Completed, "Completed"),
        new(SalesOrderShow.Cancelled, "Cancelled"),
        new(SalesOrderShow.All, "All"),
    ];

    private SalesOrderShow _show = SalesOrderShow.Open;

    public SalesOrderShow Show
    {
        get => _show;
        set
        {
            if (RaiseAndSetIfChanged(ref _show, value))
            {
                RefreshTree();
            }
        }
    }

    /// <summary>Whether <paramref name="status"/> is among those <paramref name="show"/> lists.</summary>
    public static bool Shows(SalesOrderShow show, SalesOrderStatus status) => show switch
    {
        SalesOrderShow.Open => status is SalesOrderStatus.Draft or SalesOrderStatus.Confirmed,
        SalesOrderShow.Drafts => status == SalesOrderStatus.Draft,
        SalesOrderShow.Confirmed => status == SalesOrderStatus.Confirmed,
        SalesOrderShow.Completed => status == SalesOrderStatus.Completed,
        SalesOrderShow.Cancelled => status == SalesOrderStatus.Cancelled,
        _ => true,
    };

    /// <summary>"Jolly Mart · ₱1,250.00 · Draft".</summary>
    public static string NoteOf(SalesOrderSummary order) =>
        $"{order.CustomerName} · {order.TotalAmount.ToString("N2", CultureInfo.CurrentCulture)} · {SalesOrderText.StatusOf(order.Status)}";

    protected override bool Shows(SalesOrderSummary record) => Shows(Show, record.Status);

    protected override bool Matches(SalesOrderSummary record, string search) => Holds(record.Number, search) || Holds(record.CustomerName, search);

    protected override string FolderOf(SalesOrderSummary record) => record.OrderDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    protected override string FolderTitle(string key) =>
        DateOnly.ParseExact(key, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("ddd d MMM yyyy", CultureInfo.CurrentCulture);

    protected override IEnumerable<SalesOrderSummary> InOrder(IEnumerable<SalesOrderSummary> records) =>
        records.OrderByDescending(o => o.OrderDate).ThenByDescending(o => o.Number, StringComparer.Ordinal);

    protected override void ShowEverything() => Show = SalesOrderShow.All;
}
