using AwesomeAssertions;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Pricing.Versions;

namespace TinapayanRMS.Pricing.Tests.Versions;

/// <summary>
/// A version's packaging lines read back as a product's (ProductVersionSnapshot.ToDetail), whichever way the version
/// recorded their units: by the unit of measure since alternative units were retired (2026-12-04), or, saved before, by one
/// of those, which reads as the unit of measure it comes to, else in base units. Either way it prices as it did.
/// </summary>
public class ProductVersionSnapshotPackagingTests
{
    private const int Tape = 11;
    private const int Bag = 10;

    private static readonly VersionUnitOfMeasure Inch = new(7, "inch", "in");

    private static readonly IReadOnlyList<VersionMaterial> Materials =
    [
        new(Bag, "Paper Bag", RawMaterialType.Packaging, new VersionUnitOfMeasure(5, "piece", "pc"), 1.5m, 1.65m,
            [new VersionMaterialUnit(20, new VersionUnitOfMeasure(6, "pack", "pack"), 100m, null)]),
        new(Tape, "Scotch Tape", RawMaterialType.Packaging, new VersionUnitOfMeasure(8, "millimeter", "mm"), 0.01m, 0.011m,
            [new VersionMaterialUnit(30, Inch, 25.4m, null)]),
    ];

    private static ProductVersionContent Content(params VersionPackagingLine[] lines) => new()
    {
        ProductName = "Ensaymada",
        QuantityRequired = 1,
        PackagingLines = lines,
        Materials = Materials,
    };

    [Test]
    public void A_line_a_version_saved_in_an_alternative_unit_reads_in_the_unit_of_measure_it_comes_to_and_prices_as_it_did()
    {
        var (_, detail) = ProductVersionSnapshot.ToDetail(1, Content(new VersionPackagingLine(Tape, 30, 2m), new VersionPackagingLine(Bag, 20, 0.02m)));

        detail.Lines.Select(l => (l.PackagingMaterialId, l.UnitOfMeasureId, l.UnitOfMeasure?.Abbreviation, l.QtyPerUnit)).Should().Equal(
            [(Tape, Inch.Id, "in", 2m), (Bag, null, null, 2m)],
            "an inch is a standard unit of millimetres; 0.02 of a 100-piece pack is 2 pieces");
        detail.Lines.Select(l => PricedPackagingLine.FromSaved(l, CostBasis.Buffered).CostPerUnit).Should().Equal(
            [0.5588m, 3.3m], "50.8 mm at ₱0.011, and 2 bags at ₱1.65");
    }

    [Test]
    public void A_line_saved_since_records_its_unit_of_measure_and_reads_it_back()
    {
        var millimetre = new UnitOfMeasure { Id = 8, Name = "millimeter", Abbreviation = "mm" };
        var tape = new RawMaterial
        {
            Id = Tape, Name = "Scotch Tape", Type = RawMaterialType.Packaging, BaseUnitId = millimetre.Id, BaseUnit = millimetre,
            CostPerBaseUnit = 0.01m, BufferedCostPerBaseUnit = 0.011m,
        };
        var inch = new UnitOfMeasure { Id = Inch.Id, Name = Inch.Name, Abbreviation = Inch.Abbreviation };
        var line = new PackagingLine
        {
            PackagingMaterialId = Tape, PackagingMaterial = tape, UnitOfMeasureId = inch.Id, UnitOfMeasure = inch,
            AuthoredField = PackagingLineAuthoredField.QtyPerUnit, QtyPerUnit = 2m, UnitsPerPackagingUnit = 0.5m,
        };

        var content = ProductVersionSnapshot.From(
            new Product { Id = 1, Name = "Ensaymada", QuantityRequired = 1 },
            new ProductDetail(null, [], [line], null, [], []));

        content.PackagingLines.Should().Equal([new VersionPackagingLine(Tape, null, 2m, Unit: Inch)], "the unit of measure itself, no alternative unit");
        content.Materials.Single().Units.Should().BeEmpty("none are recorded since");
        var (_, detail) = ProductVersionSnapshot.ToDetail(1, content);
        PricedPackagingLine.FromSaved(detail.Lines.Single(), CostBasis.Buffered).CostPerUnit.Should().Be(0.5588m);
    }
}
