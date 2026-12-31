using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using TinapayanRMS.Components.Pages;
using TinapayanRMS.Components.Tests.Fixtures;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Presentation.App;
using TinapayanRMS.Pricing;
using TinapayanRMS.UseCases.Reports;

namespace TinapayanRMS.Components.Tests.Pages;

/// <summary>Home: its shortcuts, the products priced below their target markup, and the latest price changes.</summary>
public class HomeTests
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.Now);

    [Test]
    public async Task It_lists_the_products_sold_below_their_target_markup_the_furthest_short_first()
    {
        await using var context = NewContext();

        var home = await ShowAsync(context);

        home.FindAll(".home-below-target tbody a").Select(a => (a.TextContent, a.GetAttribute("href"))).Should().Equal(
            [("Pandesal", "products/2"), ("Ensaymada", "products/1")], "one on its target, one with no price and one in Innovation aren't there");
        RowsOf(home, ".home-below-target")[0].Should().Equal("Pandesal", "11.00", "10.00", "50.00", "40.00");
    }

    [Test]
    public async Task It_lists_the_materials_whose_price_changed_in_the_last_30_days_the_newest_first()
    {
        await using var context = NewContext();

        var home = await ShowAsync(context);

        home.FindAll(".home-price-changes tbody a").Select(a => (a.TextContent, a.GetAttribute("href"))).Should().Equal(
            [("Gift Box", "raw-materials/1"), ("Paper Cup", "raw-materials/2")], "one changed before then, one entered at the same price and one with a first price aren't there");
        RowsOf(home, ".home-price-changes")[0][..4].Should().Equal("Gift Box", "20.00", "piece", "25.00");
    }

    [Test]
    public async Task A_load_that_finds_the_same_draws_no_table_again()
    {
        await using var context = NewContext();
        var state = context.Services.GetRequiredService<HomeState>();
        await state.LoadCommand.ExecuteAsync();
        var changes = 0;
        state.BelowTargetMarkup.CollectionChanged += (_, _) => changes++;
        state.PriceChanges.CollectionChanged += (_, _) => changes++;

        await state.LoadCommand.ExecuteAsync();

        changes.Should().Be(0);
    }

    private static BunitContext NewContext()
    {
        var context = AppServices.NewContext();
        context.Services.AddSingleton<IReportQueries>(new Bakery());
        return context.RenderingAsTheWebView();
    }

    private static async Task<IRenderedComponent<Home>> ShowAsync(BunitContext context)
    {
        var home = context.Render<Home>();
        await home.WaitForAssertionAsync(() => home.FindAll(".home-tables tbody a").Should().HaveCount(4));
        return home;
    }

    private static List<string[]> RowsOf(IRenderedComponent<Home> home, string table) =>
        [.. home.FindAll($"{table} tbody tr:not(.fill-row)").Select(row => row.Children.Select(cell => cell.TextContent.Trim()).ToArray())];

    /// <summary>Products that each cost 10.00, a gift box, and want a markup of 50%; and materials with two prices each but the last.</summary>
    private sealed class Bakery : IReportQueries
    {
        private static readonly UnitOfMeasure Piece = new() { Id = 1, Name = "piece", Abbreviation = "pc" };

        private readonly List<RawMaterial> _materials = [Material(1, "Gift Box"), Material(2, "Paper Cup"), Material(3, "Glassine"), Material(4, "Ribbon"), Material(5, "Sticker")];

        private readonly List<Product> _products =
        [
            Product(1, "Ensaymada", 14m), Product(2, "Pandesal", 11m), Product(3, "Monay", 15m), Product(4, "Pan de Coco", null),
            Product(5, "Cheese Roll", 11m, ProductStage.Innovation),
        ];

        public Task<ReportsRead> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(new ReportsRead(
            _products, _products.ToDictionary(p => p.Id, _ => Packed(_materials[0])), _materials,
            [
                Price(1, 0, 20m), Price(1, 40, 16m), Price(2, HomeState.RecentDays, 2m), Price(2, 60, 3m), Price(3, HomeState.RecentDays + 1, 2m), Price(3, 60, 1m),
                Price(4, 0, 5m), Price(4, 60, 5m), Price(5, 0, 1m),
            ],
            []));

        public Task<IReadOnlyList<ProductVersion>> ReadVersionsAsOfAsync(DateTime asOf, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ProductVersion>>([]);

        private static RawMaterial Material(int id, string name) => new()
        {
            Id = id, Name = name, Type = RawMaterialType.Packaging, Source = RawMaterialSource.Purchased, BaseUnitId = Piece.Id, BaseUnit = Piece,
            CostPerBaseUnit = 10m, BufferedCostPerBaseUnit = 10m,
        };

        private static Product Product(int id, string name, decimal? price, ProductStage stage = ProductStage.Production) =>
            new() { Id = id, Name = name, Stage = stage, QuantityRequired = 1, CurrentPrice = price };

        private static ProductDetail Packed(RawMaterial box) => new(
            null, [], [new PackagingLine { PackagingMaterialId = box.Id, PackagingMaterial = box, AuthoredField = PackagingLineAuthoredField.QtyPerUnit, QtyPerUnit = 1m }],
            new CostingParameters { MarkupPercent = 50m }, [], []);

        private static RawMaterialPriceHistory Price(int material, int daysAgo, decimal price) => new() { RawMaterialId = material, Date = Today.AddDays(-daysAgo), Price = price };
    }
}
