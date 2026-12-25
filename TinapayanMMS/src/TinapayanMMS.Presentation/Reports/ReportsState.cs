using System.Reactive;
using System.Reactive.Subjects;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.UseCases.Reports;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Reports;

/// <summary>A report to export, by its title, as a workbook or as CSV.</summary>
public sealed record ReportExport(string Title, bool AsCsv);

/// <summary>
/// The reports: five tables, each a screen of its own (<see cref="Reports"/>), worked out on the server from the movement log
/// (IReportQueries). Stock on Hand is as of a day; the Stock Card is of an item between two days, Consumption per
/// Department between two days, and Purchase Order Status of the open orders and the rest ordered between two days; a new day or item reads that table again, a newer one cancelling a read still running.
/// </summary>
public sealed class ReportsState : ScreenState, IDisposable
{
    public const string StockOnHandTitle = "Stock on Hand";
    public const string StockCardTitle = "Stock Card";
    public const string ConsumptionTitle = "Consumption per Department";
    public const string LowStockTitle = "Low Stock";
    public const string OrderStatusTitle = "Purchase Order Status";

    /// <summary>The reports, each by its title and its name in its address (reports/low-stock).</summary>
    public static IReadOnlyList<(string Name, string Title)> Reports { get; } =
    [
        ("stock-on-hand", StockOnHandTitle), ("stock-card", StockCardTitle), ("consumption", ConsumptionTitle),
        ("low-stock", LowStockTitle), ("purchase-order-status", OrderStatusTitle),
    ];

    private readonly IReportQueries _queries;
    private readonly TimeProvider _clock;
    private readonly Subject<Unit> _stockOnHandWanted = new();
    private readonly Subject<Unit> _stockCardWanted = new();
    private readonly Subject<Unit> _consumptionWanted = new();
    private readonly Subject<Unit> _orderStatusWanted = new();

    public ReportsState(IReportQueries queries, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _queries = queries;
        _clock = clock;
        var today = Today;
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        _asOf = today;
        (_cardFrom, _cardTo) = (monthStart, today);
        (_consumptionFrom, _consumptionTo) = (monthStart, today);
        LoadLatest(_stockOnHandWanted, (_, ct) => LoadStockOnHandAsync(ct));
        LoadLatest(_stockCardWanted, (_, ct) => LoadStockCardAsync(ct));
        LoadLatest(_consumptionWanted, (_, ct) => LoadConsumptionAsync(ct));
        LoadLatest(_orderStatusWanted, (_, ct) => LoadOrderStatusAsync(ct));
        ExportCommand = new ScreenCommand<ReportExport>(ExportAsync);
        _loads = new()
        {
            [StockOnHandTitle] = ScreenCommand.Of(() => _stockOnHandWanted.OnNext(Unit.Default)),
            [StockCardTitle] = new ScreenCommand(() => LoadSafelyAsync(async () =>
            {
                Items = await _queries.ItemsAsync(CancellationToken.None);
                _stockCardWanted.OnNext(Unit.Default);
            })),
            [ConsumptionTitle] = ScreenCommand.Of(() => _consumptionWanted.OnNext(Unit.Default)),
            [LowStockTitle] = new ScreenCommand(() => LoadSafelyAsync(async () => LowStock.ReplaceWith(await _queries.LowStockAsync(CancellationToken.None)))),
            [OrderStatusTitle] = ScreenCommand.Of(() => _orderStatusWanted.OnNext(Unit.Default)),
        };
    }

    private readonly Dictionary<string, ScreenCommand> _loads;

    /// <summary>Reads the report titled <paramref name="title"/>, and no other.</summary>
    public ScreenCommand LoadOf(string title) => _loads[title];

    /// <summary>Saves a table as it's shown, in its order and with its filters, where the Save dialog says.</summary>
    public ScreenCommand<ReportExport> ExportCommand { get; }

    /// <summary>Input: what to export. Output: where it was saved, or null when the user cancelled. The page's grids write it.</summary>
    public Interaction<ReportExport, string?> Export { get; } = new();

    private IReadOnlyList<ReportItemChoice> _items = [];

    /// <summary>The items to pick a Stock Card for: the active ones, and any inactive one already picked.</summary>
    public IReadOnlyList<ReportItemChoice> Items
    {
        get => _items;
        private set => RaiseAndSetIfChanged(ref _items, value);
    }

    public TableRows<StockOnHandRow> StockOnHand { get; } = [];

    public TableRows<StockCardRow> StockCard { get; } = [];

    public TableRows<ConsumptionRow> Consumption { get; } = [];

    public TableRows<LowStockRow> LowStock { get; } = [];

    public TableRows<OrderStatusRow> OrderStatus { get; } = [];

    /// <summary>The days <see cref="OrderStatus"/>'s rows were read for, which a read that failed leaves behind the ones picked; null before the first.</summary>
    public (DateOnly From, DateOnly To)? OrderStatusDays { get; private set; }

    private DateOnly _asOf;

    /// <summary>The day Stock on Hand is as of, at its end.</summary>
    public DateOnly AsOf
    {
        get => _asOf;
        set
        {
            if (RaiseAndSetIfChanged(ref _asOf, value))
            {
                _stockOnHandWanted.OnNext(Unit.Default);
            }
        }
    }

    private int? _cardItemId;

    public int? CardItemId
    {
        get => _cardItemId;
        set
        {
            if (RaiseAndSetIfChanged(ref _cardItemId, value))
            {
                _stockCardWanted.OnNext(Unit.Default);
            }
        }
    }

    private DateOnly _cardFrom;

    public DateOnly CardFrom
    {
        get => _cardFrom;
        set
        {
            if (RaiseAndSetIfChanged(ref _cardFrom, value))
            {
                _stockCardWanted.OnNext(Unit.Default);
            }
        }
    }

    private DateOnly _cardTo;

    public DateOnly CardTo
    {
        get => _cardTo;
        set
        {
            if (RaiseAndSetIfChanged(ref _cardTo, value))
            {
                _stockCardWanted.OnNext(Unit.Default);
            }
        }
    }

    private string _cardSummary = string.Empty;

    /// <summary>"Opening 0 kg · Closing 45.5 kg" under the Stock Card; empty with no item picked.</summary>
    public string CardSummary
    {
        get => _cardSummary;
        private set => RaiseAndSetIfChanged(ref _cardSummary, value);
    }

    private DateOnly _consumptionFrom;

    public DateOnly ConsumptionFrom
    {
        get => _consumptionFrom;
        set
        {
            if (RaiseAndSetIfChanged(ref _consumptionFrom, value))
            {
                _consumptionWanted.OnNext(Unit.Default);
            }
        }
    }

    private DateOnly _consumptionTo;

    public DateOnly ConsumptionTo
    {
        get => _consumptionTo;
        set
        {
            if (RaiseAndSetIfChanged(ref _consumptionTo, value))
            {
                _consumptionWanted.OnNext(Unit.Default);
            }
        }
    }

    private DateOnly? _ordersFrom;

    /// <summary>
    /// The first day Purchase Order Status shows the orders no longer open of, by the day ordered; the open ones always show.
    /// 30 days ago until it's picked, moving on with the day in an app left open.
    /// </summary>
    public DateOnly OrdersFrom
    {
        get => _ordersFrom ?? Today.AddDays(-30);
        set
        {
            if (value != OrdersFrom)
            {
                RaiseAndSetIfChanged(ref _ordersFrom, value);
                _orderStatusWanted.OnNext(Unit.Default);
            }
        }
    }

    private DateOnly? _ordersTo;

    /// <summary>The last day, as <see cref="OrdersFrom"/> is the first: today until it's picked.</summary>
    public DateOnly OrdersTo
    {
        get => _ordersTo ?? Today;
        set
        {
            if (value != OrdersTo)
            {
                RaiseAndSetIfChanged(ref _ordersTo, value);
                _orderStatusWanted.OnNext(Unit.Default);
            }
        }
    }

    private DateOnly Today => DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);

    private async Task LoadStockOnHandAsync(CancellationToken cancellationToken)
    {
        var rows = await _queries.StockOnHandAsync(AsOf, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        StockOnHand.ReplaceWith(rows);
    }

    private async Task LoadStockCardAsync(CancellationToken cancellationToken)
    {
        if (CardItemId is not { } itemId)
        {
            StockCard.ReplaceWith([]);
            CardSummary = string.Empty;
            return;
        }

        var card = await _queries.StockCardAsync(itemId, CardFrom, CardTo, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        StockCard.ReplaceWith(card.Lines);
        CardSummary = $"Opening {Quantity(card.Opening)} {card.Unit} · Closing {Quantity(card.Closing)} {card.Unit}";
    }

    private async Task LoadConsumptionAsync(CancellationToken cancellationToken)
    {
        var rows = await _queries.ConsumptionAsync(ConsumptionFrom, ConsumptionTo, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        Consumption.ReplaceWith(rows);
    }

    private async Task LoadOrderStatusAsync(CancellationToken cancellationToken)
    {
        var (from, to) = (OrdersFrom, OrdersTo);
        var rows = await _queries.PurchaseOrderStatusAsync(from, to, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        OrderStatusDays = (from, to);
        OrderStatus.ReplaceWith(rows);
    }

    private Task ExportAsync(ReportExport export) => RunSafelyAsync(async () =>
    {
        var path = await Export.Handle(export);
        if (path is not null)
        {
            SuccessMessage = $"Saved {Path.GetFileName(path)} in {Path.GetDirectoryName(path)}.";
        }
    });

    private static string Quantity(decimal value) => value.ToString("#,0.####", System.Globalization.CultureInfo.CurrentCulture);

    public void Dispose()
    {
        _stockOnHandWanted.Dispose();
        _stockCardWanted.Dispose();
        _consumptionWanted.Dispose();
        _orderStatusWanted.Dispose();
    }
}
