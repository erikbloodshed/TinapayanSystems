using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Pricing;
using TinapayanRMS.Pricing.Versions;
using TinapayanRMS.UseCases.PriceSimulator;
using TinapayanRMS.UseCases.Reports;

namespace TinapayanRMS.Components.Tests.Fixtures;

/// <summary>
/// A bakery as the database gives it to the screens that price every product (Reports, the Price Simulator), with no database.
/// Each product is only its packaging, so its base cost is that: Cheese Roll two glassines (1.02), in no folder and with no
/// price; Ensaymada a gift box (21.00) at 28.00; Pandesal a paper cup (2.20) at 3.00. The box's and the glassine's buffers are
/// below their 10% target, and the box was cheaper when Ensaymada's version 2 was saved.
/// </summary>
internal sealed class SavedBakery : IReportQueries, IPriceSimulatorQueries
{
    public const int CheeseRollId = 11;
    public const int EnsaymadaId = 12;
    public const int PandesalId = 13;
    public const int GiftBoxId = 1;
    public const int GlassineId = 2;

    private const int BreadsFolderId = 21;

    private static readonly UnitOfMeasure Piece = new() { Id = 1, Name = "piece", Abbreviation = "pc" };

    private readonly List<RawMaterial> _materials =
    [
        Material(GiftBoxId, "Gift Box", "Boxes", 20m, 21m),
        Material(GlassineId, "Glassine", "Liners", 0.5m, 0.51m),
        Material(3, "Paper Cup", "Boxes", 2m, 2.2m),
    ];

    private readonly List<Product> _products =
    [
        Product(CheeseRollId, "Cheese Roll", "Rolls", null, null),
        Product(EnsaymadaId, "Ensaymada", "Breads", BreadsFolderId, 28m),
        Product(PandesalId, "Pandesal", "Breads", BreadsFolderId, 3m),
    ];

    private Dictionary<int, ProductDetail> Details => new()
    {
        [CheeseRollId] = PackedIn(_materials[1], 2m),
        [EnsaymadaId] = PackedIn(_materials[0], 1m),
        [PandesalId] = PackedIn(_materials[2], 1m),
    };

    private static RawMaterial Material(int id, string name, string category, decimal cost, decimal buffered) => new()
    {
        Id = id, Name = name, Type = RawMaterialType.Packaging, Category = new RawMaterialCategory { Name = category }, Source = RawMaterialSource.Purchased,
        BaseUnitId = Piece.Id, BaseUnit = Piece, CostPerBaseUnit = cost, BufferedCostPerBaseUnit = buffered, CostBufferPercent = 10m,
    };

    private static Product Product(int id, string name, string category, int? folderId, decimal? price) =>
        new() { Id = id, Name = name, Category = new ProductCategory { Name = category }, FolderId = folderId, QuantityRequired = 1, CurrentPrice = price };

    private static ProductDetail PackedIn(RawMaterial material, decimal pieces) => new(
        null, [], [new PackagingLine { PackagingMaterialId = material.Id, PackagingMaterial = material, AuthoredField = PackagingLineAuthoredField.QtyPerUnit, QtyPerUnit = pieces }], null, [], []);

    Task<ReportsRead> IReportQueries.ReadAsync(CancellationToken cancellationToken) => Task.FromResult(new ReportsRead(
        _products,
        Details,
        _materials,
        [
            new() { RawMaterialId = GiftBoxId, Date = new(2026, 12, 1), Price = 20m },
            new() { RawMaterialId = GiftBoxId, Date = new(2026, 11, 1), Price = 16m },
        ],
        [],
        [new ProductFolder { Id = BreadsFolderId, Name = "Breads" }]));

    public Task<IReadOnlyList<ProductVersion>> ReadVersionsAsOfAsync(DateTime asOf, CancellationToken cancellationToken)
    {
        var then = ProductVersionSnapshot.From(_products[1], PackedIn(Material(GiftBoxId, "Gift Box", "Boxes", 16m, 16m), 1m));
        return Task.FromResult<IReadOnlyList<ProductVersion>>([new() { ProductId = EnsaymadaId, Number = 2, SavedAt = new(2026, 11, 20, 9, 0, 0), Content = then.ToJson() }]);
    }

    Task<PriceSimulatorRead> IPriceSimulatorQueries.ReadAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new PriceSimulatorRead(_products, Details, _materials, [], [new() { RawMaterialId = GiftBoxId, Brand = "Carton Co", Price = 20m }], []));

    public Task<IReadOnlyList<PriceScenario>> ReadScenariosAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<PriceScenario>>([]);
}
