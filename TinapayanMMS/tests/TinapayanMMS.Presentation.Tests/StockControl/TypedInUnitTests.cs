using AwesomeAssertions;
using TinapayanMMS.Presentation.Returns;
using TinapayanMMS.Presentation.StockControl;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Returns;

namespace TinapayanMMS.Presentation.Tests.StockControl;

/// <summary>
/// A stock form's row says which standard unit its figures were typed in (docs/adr/0044): the item read again in another
/// unit leaves it as it was, so the save refuses the line, until its figure is typed again.
/// </summary>
public class TypedInUnitTests
{
    private const int Kilogram = 1;
    private const int Gram = 2;

    private static readonly ReceivingItemChoice InKilograms = new(7, "F1", "Flour", true, false, null, null, string.Empty, Kilogram, null, null, null, null);
    private static readonly ReceivingItemChoice InGrams = InKilograms with { StandardUnitId = Gram };

    [Test]
    public void A_transfer_row_keeps_the_unit_its_quantity_was_typed_in_until_it_s_typed_again()
    {
        var row = new StockTransferLineRow { Item = InKilograms, Quantity = 5m };

        row.Item = InGrams;
        var afterReading = row.TypedInUnitId;
        row.Quantity = 5000m;

        (afterReading, row.TypedInUnitId, row.ToSnapshot().TypedInUnitId).Should().Be(((int?)Kilogram, (int?)Gram, (int?)Gram));
    }

    [Test]
    public void An_adjustment_row_keeps_the_unit_its_change_was_typed_in_until_it_s_typed_again()
    {
        var row = new StockAdjustmentLineRow { Item = InKilograms, Wasted = 5m };

        row.Item = InGrams;
        var afterReading = row.TypedInUnitId;
        row.Wasted = 5000m;

        (afterReading, row.TypedInUnitId, row.ToSnapshot().TypedInUnitId).Should().Be(((int?)Kilogram, (int?)Gram, (int?)Gram));
    }

    [Test]
    public void A_return_row_keeps_the_unit_its_quantity_was_typed_in_until_it_s_typed_again()
    {
        var unit = Kilogram;
        var released = new ReturnableLine(3, "MIS-2026-0001", new DateOnly(2026, 12, 9), 1, "Production", InKilograms.Id, 4, "L1", null, 1, "Warehouse", string.Empty, 5m, 0m);
        var row = new StoresReturnLineRow { StandardUnitOf = _ => unit };
        row.Released = released;
        row.Quantity = 2m;

        unit = Gram;
        row.Released = released with { Released = 5000m };
        var afterReading = row.TypedInUnitId;
        row.Quantity = 2000m;

        (afterReading, row.TypedInUnitId, row.ToSnapshot().TypedInUnitId).Should().Be(((int?)Kilogram, (int?)Gram, (int?)Gram));
    }

    [Test]
    public void Another_item_picked_takes_its_unit()
    {
        var row = new StockTransferLineRow { Item = InKilograms, Quantity = 5m };

        row.Item = InGrams with { Id = 8 };

        row.TypedInUnitId.Should().Be(Gram);
    }
}
