using Tinapayan.Shared.Presentation.Screens;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Presentation.Reports;
using TinapayanRMS.Pricing;
using TinapayanRMS.UseCases.Reports;
using ILogger = Serilog.ILogger;

namespace TinapayanRMS.Presentation.App;

/// <summary>
/// Home: the products sold for less than their target markup, and the raw materials whose price has lately changed, each as its report
/// has it (<see cref="ReportsState"/>).
/// </summary>
public sealed class HomeState : ScreenState
{
    /// <summary>How long a price change stays on Home.</summary>
    public const int RecentDays = 30;

    private readonly IReportQueries _queries;
    private readonly TimeProvider _clock;

    public HomeState(IReportQueries queries, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _queries = queries;
        _clock = clock;
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(LoadAsync));
    }

    public ScreenCommand LoadCommand { get; }

    /// <summary>The products whose current price earns less than their target markup, the furthest short first.</summary>
    public TableRows<ProductCostRow> BelowTargetMarkup { get; } = [];

    /// <summary>The purchased materials whose latest price, up to <see cref="RecentDays"/> old, changed their cost, the newest first.</summary>
    public TableRows<RawMaterialPriceSummaryRow> PriceChanges { get; } = [];

    private async Task LoadAsync()
    {
        var since = _clock.GetLocalNow().Date.AddDays(-RecentDays);

        // Read and priced off the UI thread, as Reports does.
        var (below, changes) = await Task.Run(async () =>
        {
            var read = await _queries.ReadAsync(CancellationToken.None);
            return (BelowTargetIn(read), ChangesIn(read, since));
        });
        BelowTargetMarkup.ReplaceWith(below);
        PriceChanges.ReplaceWith(changes);
    }

    private static List<ProductCostRow> BelowTargetIn(ReportsRead read) =>
    [
        .. read.Products
            .Select(product => SavedProductReader.Build(product, read.Details[product.Id], CostBasis.Buffered))
            .Select(saved => new ProductCostRow(saved.Product, saved.Costs, ProductFolderRules.PathTitle(read.Folders, saved.Product.FolderId), saved.SectionsWithoutPieceSize))
            .Where(row => row.ShortOfTargetMarkup is not null)
            .OrderByDescending(row => row.ShortOfTargetMarkup)
            .ThenBy(row => row.ProductName),
    ];

    private static List<RawMaterialPriceSummaryRow> ChangesIn(ReportsRead read, DateTime since)
    {
        var history = read.PriceHistory.ToLookup(price => price.RawMaterialId);
        return
        [
            .. read.Materials.Where(material => material.Source == RawMaterialSource.Purchased)
                .Select(material => new RawMaterialPriceSummaryRow(material, [.. history[material.Id]]))
                .Where(row => row.PriceDate >= since && row.ChangePercent is not (null or 0m))
                .OrderByDescending(row => row.PriceDate)
                .ThenBy(row => row.Name),
        ];
    }
}
