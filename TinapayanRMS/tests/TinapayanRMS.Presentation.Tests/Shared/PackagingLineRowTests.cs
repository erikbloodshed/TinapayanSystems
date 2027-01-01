using AwesomeAssertions;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Pricing;
using TinapayanRMS.Presentation.Shared;

namespace TinapayanRMS.Presentation.Tests.Shared;

/// <summary>
/// The row behind every packaging table: a quantity typed in the material's base unit or in a standard unit of its kind
/// among the business's Units of Measure (an inch of ribbon measured in centimetres), which is what the line stores, and the
/// base-unit figure and cost that follow from it.
/// </summary>
public class PackagingLineRowTests
{
    /// <summary>
    /// One such row used to throw on every read, and every read of all the products failed with it (Reports, Print, the
    /// Recipe API). The database refuses one now (CK_PackagingLines_AuthoredQuantity), so this is only ever an edit from
    /// before it or outside it, which should cost nothing and be there to put right.
    /// </summary>
    [Test]
    [Arguments(PackagingLineAuthoredField.QtyPerUnit)]
    [Arguments(PackagingLineAuthoredField.UnitsPerPackagingUnit)]
    public void A_saved_line_with_a_quantity_of_0_reads_as_costing_nothing(PackagingLineAuthoredField authoredField)
    {
        var row = PackagingLineRow.FromSaved(
            new PackagingLine { PackagingMaterial = Box(), AuthoredField = authoredField, QtyPerUnit = 0m, UnitsPerPackagingUnit = 0m }, UnitsOfMeasure);

        row.QtyPerUnit.Should().Be(0m);
        row.CostPerUnit.Should().Be(0m);
    }

    private static readonly UnitOfMeasure Centimeter = new() { Id = 10, Name = "centimeter", Abbreviation = "cm" };
    private static readonly UnitOfMeasure Meter = new() { Id = 11, Name = "meter", Abbreviation = "m" };
    private static readonly UnitOfMeasure Piece = new() { Id = 12, Name = "piece", Abbreviation = "pc" };
    private static readonly UnitOfMeasure Inch = new() { Id = 13, Name = "inch", Abbreviation = "in" };

    /// <summary>The business's Units of Measure.</summary>
    private static readonly IReadOnlyList<UnitOfMeasure> UnitsOfMeasure = [Centimeter, Meter, Piece, Inch];

    /// <summary>Ribbon at ₱0.05 a cm buffered (₱0.04 unbuffered).</summary>
    private static RawMaterial Ribbon() => new()
    {
        Id = 1,
        Name = "Ribbon",
        Type = RawMaterialType.Packaging,
        BaseUnitId = Centimeter.Id,
        BaseUnit = Centimeter,
        CostPerBaseUnit = 0.04m,
        BufferedCostPerBaseUnit = 0.05m,
    };

    /// <summary>A gift box at ₱30 a piece, which no standard unit measures.</summary>
    private static RawMaterial Box() => new()
    {
        Id = 2,
        Name = "Gift Box",
        Type = RawMaterialType.Packaging,
        BaseUnitId = Piece.Id,
        BaseUnit = Piece,
        BufferedCostPerBaseUnit = 30m,
    };

    [Test]
    public void Switched_to_unbuffered_a_row_reprices_its_units_and_its_line_and_keeps_its_unit()
    {
        var row = new PackagingLineRow(Ribbon(), 2m, Meter, UnitsOfMeasure);
        row.CostBasis.Should().Be(CostBasis.Buffered);
        (row.UnitCost, row.CostPerUnit).Should().Be((5m, 10m));
        List<string?> changed = [];
        row.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        row.CostBasis = CostBasis.Unbuffered;

        row.UnitOptions.Select(o => o.UnitCost).Should().Equal(0.04m, 4m, 0.1016m);
        row.UnitKey.Should().Be(Meter.Id);
        (row.UnitCost, row.CostPerUnit).Should().Be((4m, 8m), "2 m of 100 cm at ₱0.04 a cm");
        changed.Should().Contain([nameof(PackagingLineRow.UnitCost), nameof(PackagingLineRow.CostPerUnit)]);

        row.CostBasis = CostBasis.Buffered;

        (row.UnitCost, row.CostPerUnit).Should().Be((5m, 10m));
    }

    [Test]
    public void A_row_offers_its_materials_base_unit_first_then_the_standard_units_of_its_kind_largest_first()
    {
        var row = new PackagingLineRow(Ribbon(), 30m, unitsOfMeasure: UnitsOfMeasure);

        row.UnitOptions.Select(o => (o.Key, o.Abbreviation, o.BaseUnitsPerUnit, o.UnitCost)).Should().Equal(
            (PackagingUnitChoice.BaseUnitKey, "cm", 1m, 0.05m),
            (Meter.Id, "m", 100m, 5m),
            (Inch.Id, "in", 2.54m, 0.127m));
        row.UnitKey.Should().Be(PackagingUnitChoice.BaseUnitKey, "a line with no unit is in the base unit");
        row.UnitOfMeasureId.Should().BeNull();
        new PackagingLineRow(Box(), 1m, unitsOfMeasure: UnitsOfMeasure).UnitOptions.Should().ContainSingle("pieces have no standard unit of their kind");
    }

    [Test]
    public void A_quantity_in_a_standard_unit_converts_to_base_units_and_is_costed_through_them()
    {
        var row = new PackagingLineRow(Ribbon(), 1m, Meter, UnitsOfMeasure);

        row.UnitKey.Should().Be(Meter.Id);
        row.UnitOfMeasureId.Should().Be(Meter.Id, "the line stores the unit it was typed in, not the base-unit figure");
        row.QtyPerUnit.Should().Be(1m);
        row.BaseQty.Should().Be(100m);
        row.UnitCost.Should().Be(5m, "one metre costs ₱5.00");
        row.CostPerUnit.Should().Be(5m, "1 m is 100 cm at ₱0.05");
    }

    [Test]
    public void A_saved_lines_unit_is_offered_even_when_the_screens_list_hasnt_it()
    {
        var row = new PackagingLineRow(Ribbon(), 2m, Inch, unitsOfMeasure: []);

        row.UnitKey.Should().Be(Inch.Id, "a unit the row did not offer would read the 2 as centimetres");
        row.BaseQty.Should().Be(5.08m);
    }

    [Test]
    public void UnitCost_is_what_one_of_the_picked_unit_costs_not_the_lines_total()
    {
        // Two metres: UnitCost stays what ONE costs, while CostPerUnit (the line's total) is for both.
        var row = new PackagingLineRow(Ribbon(), 2m, Meter, UnitsOfMeasure);

        row.UnitCost.Should().Be(5m, "what one metre costs, whatever the quantity");
        row.CostPerUnit.Should().Be(10m, "2 m are 200 cm at ₱0.05");
    }

    [Test]
    public void Picking_a_unit_reprices_the_row_without_the_quantity_changing()
    {
        var row = new PackagingLineRow(Ribbon(), 2m, unitsOfMeasure: UnitsOfMeasure);

        row.UnitCost.Should().Be(0.05m, "a cm costs ₱0.05");
        row.CostPerUnit.Should().Be(0.10m, "2 cm at ₱0.05");

        row.UnitKey = Meter.Id;

        row.QtyPerUnit.Should().Be(2m, "what was typed stays typed");
        row.BaseQty.Should().Be(200m);
        row.UnitCost.Should().Be(5m, "now priced per metre, not per cm");
        row.CostPerUnit.Should().Be(10m, "2 m are 200 cm at ₱0.05");
    }

    [Test]
    public void A_material_whose_kind_the_rows_unit_isnt_puts_the_row_back_in_its_base_unit()
    {
        var box = Box();
        var row = new PackagingLineRow(id => id == box.Id ? box : null, UnitsOfMeasure)
        {
            PackagingMaterialId = box.Id,
            UnitKey = Meter.Id,
        };

        row.UnitKey.Should().Be(PackagingUnitChoice.BaseUnitKey, "a box cannot be counted in metres");
        row.UnitOfMeasureId.Should().BeNull();
        var onlyOption = row.UnitOptions.Should().ContainSingle().Subject;
        onlyOption.Abbreviation.Should().Be("pc");
        onlyOption.UnitCost.Should().Be(30m);
    }

    [Test]
    public void Resolve_keeps_the_unit_when_it_swaps_in_a_refreshed_copy_of_the_material()
    {
        var row = new PackagingLineRow(Ribbon(), 1m, Meter, UnitsOfMeasure);
        var refreshed = Ribbon();
        refreshed.BufferedCostPerBaseUnit = 0.06m;

        PackagingLineRow.Resolve([row], new Dictionary<int, RawMaterial> { [refreshed.Id] = refreshed });

        row.PackagingMaterial.Should().BeSameAs(refreshed);
        row.UnitKey.Should().Be(Meter.Id, "the refreshed material is still measured in centimetres");
        row.UnitCost.Should().Be(6m, "one metre now costs ₱0.06 × 100");
        row.CostPerUnit.Should().Be(6m, "100 cm at the new ₱0.06");
    }

    [Test]
    public void CompleteLines_carries_each_rows_unit()
    {
        var ribbon = Ribbon();
        var box = Box();
        var rows = new[] { new PackagingLineRow(ribbon, 1m, Meter, UnitsOfMeasure), new PackagingLineRow(box, 1m) };

        var lines = PackagingLineRow.CompleteLines(rows, "set");

        lines.Select(l => (l.PackagingMaterial.Id, l.UnitOfMeasureId, l.QtyPerUnit)).Should().Equal(
            (ribbon.Id, Meter.Id, 1m),
            (box.Id, null, 1m));
    }
}
