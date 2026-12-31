using AwesomeAssertions;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.MaterialTransfers;
using TinapayanMMS.Presentation.Purchasing;
using TinapayanMMS.Presentation.StockControl;
using TinapayanMMS.Presentation.StockReturns;

namespace TinapayanMMS.Presentation.Tests.Shared;

/// <summary>What each form's statuses come to: the colour its badge has, in the list and on the form.</summary>
public class FormToneTests
{
    [Test]
    [Arguments(PurchaseOrderStatus.Draft, FormTone.Open)]
    [Arguments(PurchaseOrderStatus.Submitted, FormTone.Open)]
    [Arguments(PurchaseOrderStatus.Approved, FormTone.Open)]
    [Arguments(PurchaseOrderStatus.Placed, FormTone.Open)]
    [Arguments(PurchaseOrderStatus.PartlyReceived, FormTone.Partial)]
    [Arguments(PurchaseOrderStatus.Received, FormTone.Done)]
    [Arguments(PurchaseOrderStatus.ClosedShort, FormTone.Done)]
    [Arguments(PurchaseOrderStatus.Cancelled, FormTone.Cancelled)]
    [Arguments(PurchaseOrderStatus.Declined, FormTone.Cancelled)]
    public void An_orders(PurchaseOrderStatus status, FormTone tone) => PurchaseOrdersState.ToneOf(status).Should().Be(tone);

    [Test]
    [Arguments(AdjustmentStatus.Draft, FormTone.Draft)]
    [Arguments(AdjustmentStatus.Submitted, FormTone.Draft)]
    [Arguments(AdjustmentStatus.Posted, FormTone.Done)]
    [Arguments(AdjustmentStatus.Declined, FormTone.Cancelled)]
    public void An_adjustments(AdjustmentStatus status, FormTone tone) => StockAdjustmentsState.ToneOf(status).Should().Be(tone);

    [Test]
    [Arguments(CountSheetStatus.Open, FormTone.Open)]
    [Arguments(CountSheetStatus.InProgress, FormTone.Open)]
    [Arguments(CountSheetStatus.Completed, FormTone.Done)]
    [Arguments(CountSheetStatus.Cancelled, FormTone.Cancelled)]
    public void A_count_sheets(CountSheetStatus status, FormTone tone) => CountSheetsState.ToneOf(status).Should().Be(tone);

    [Test]
    public void The_forms_of_two_steps_are_a_draft_or_done()
    {
        (MaterialTransfersState.ToneOf(MaterialTransferStatus.Draft), MaterialTransfersState.ToneOf(MaterialTransferStatus.Transferred)).Should().Be((FormTone.Draft, FormTone.Done));
        (StockReturnsState.ToneOf(ReturnStatus.Draft), StockReturnsState.ToneOf(ReturnStatus.Returned)).Should().Be((FormTone.Draft, FormTone.Done));
        (StockTransfersState.ToneOf(ReceiptStatus.Draft), StockTransfersState.ToneOf(ReceiptStatus.Posted)).Should().Be((FormTone.Draft, FormTone.Done));
    }
}
