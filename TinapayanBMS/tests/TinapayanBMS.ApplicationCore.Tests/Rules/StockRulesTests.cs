using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.ApplicationCore.Tests.Rules;

public class StockRulesTests
{
    private static readonly StockLocation Warehouse = new() { Id = 2, Name = "Warehouse", Store = StockStore.Primary, IsActive = true };

    private static StockReceipt Receipt(params StockReceiptLine[] lines) =>
        new() { ReceivedAt = new DateTime(2026, 12, 1, 8, 0, 0), LocationId = 2, Supplier = " Golden Mills ", DeliveryReference = " ", ReceivedBy = "Pia Santos", Lines = [.. lines] };

    private static StockReceiptLine Line(string lot = "GM-1", int expiryDay = 1, bool accepted = true, string? reason = null) =>
        new() { RmsMaterialId = 1, MaterialName = "Flour", Quantity = 25000m, Lot = lot, Expiry = new DateOnly(2026, 12, expiryDay), IsAccepted = accepted, RejectReason = reason };

    [Test]
    public void A_receipt_is_tidied_and_a_passed_lines_reason_is_dropped()
    {
        var receipt = Receipt(Line(" GM-1 ", reason: "Noted"));

        StockRules.EnsureValidReceipt(receipt, Warehouse);

        (receipt.Supplier, receipt.DeliveryReference, receipt.Lines[0].Lot, receipt.Lines[0].RejectReason).Should().Be(("Golden Mills", null, "GM-1", null));
    }

    [Test]
    public void A_line_that_expired_before_it_arrived_is_rejected_not_passed_and_a_rejection_says_why()
    {
        var sameDay = () => StockRules.EnsureValidReceipt(Receipt(Line(expiryDay: 1), Line("GM-2", expiryDay: 1)), Warehouse);
        var expiredBefore = () => StockRules.EnsureValidReceipt(new StockReceipt
        {
            ReceivedAt = new DateTime(2026, 12, 2, 8, 0, 0), Supplier = "Golden Mills", ReceivedBy = "Pia Santos", Lines = [Line()],
        }, Warehouse);
        var noReason = () => StockRules.EnsureValidReceipt(Receipt(Line(accepted: false)), Warehouse);

        sameDay.Should().NotThrow("a lot expiring on the day it arrives is in date that day");
        expiredBefore.Should().Throw<BusinessRuleException>().WithMessage("Flour's lot GM-1 expired on 1 Dec 2026, before it arrived: reject it*");
        noReason.Should().Throw<BusinessRuleException>().WithMessage("Say why Flour's lot GM-1 was rejected*");
        StockRules.EnsureValidReceipt(new StockReceipt
        {
            ReceivedAt = new DateTime(2026, 12, 2, 8, 0, 0), Supplier = "Golden Mills", ReceivedBy = "Pia Santos", Lines = [Line(accepted: false, reason: "Expired")],
        }, Warehouse);
    }

    [Test]
    public void A_receipt_needs_a_supplier_a_line_a_lot_and_grams_and_an_active_location()
    {
        StockReceipt WithSupplier(string supplier) => new() { ReceivedAt = new DateTime(2026, 12, 1), Supplier = supplier, Lines = [Line()] };

        FluentActions.Invoking(() => StockRules.EnsureValidReceipt(WithSupplier(" "), Warehouse)).Should().Throw<BusinessRuleException>().WithMessage("Name the supplier*");
        FluentActions.Invoking(() => StockRules.EnsureValidReceipt(Receipt(), Warehouse)).Should().Throw<BusinessRuleException>().WithMessage("Add what was delivered*");
        FluentActions.Invoking(() => StockRules.EnsureValidReceipt(Receipt(Line(" ")), Warehouse)).Should().Throw<BusinessRuleException>().WithMessage("Give Flour's lot number*");
        var noGrams = Line();
        noGrams.Quantity = 0m;
        FluentActions.Invoking(() => StockRules.EnsureValidReceipt(Receipt(noGrams), Warehouse)).Should().Throw<BusinessRuleException>().WithMessage("Give the grams of Flour*");
        var setAside = new StockLocation { Id = 3, Name = "Old Shed", Store = StockStore.Primary, IsActive = false };
        FluentActions.Invoking(() => StockRules.EnsureValidReceipt(Receipt(Line()), setAside)).Should().Throw<BusinessRuleException>().WithMessage("Old Shed is set aside*");
    }

    [Test]
    public void A_loss_needs_grams_a_reason_and_QA_besides_whoever_posts_it()
    {
        var loss = new StockLoss(2, 1, " GM-1 ", new DateOnly(2027, 1, 1), 500m, " Spilled ", "Pia Santos", "Carla Diaz");

        StockRules.TidyLoss(loss).Should().Be(loss with { Lot = "GM-1", Reason = "Spilled" });
        FluentActions.Invoking(() => StockRules.TidyLoss(loss with { Grams = 0m })).Should().Throw<BusinessRuleException>().WithMessage("Give the grams lost*");
        FluentActions.Invoking(() => StockRules.TidyLoss(loss with { Reason = " " })).Should().Throw<BusinessRuleException>().WithMessage("Say why it was lost*");
        FluentActions.Invoking(() => StockRules.TidyLoss(loss with { ConfirmedBy = "pia santos" })).Should().Throw<BusinessRuleException>().WithMessage("QA initials a loss*");
    }

    [Test]
    public void Nothing_is_taken_from_a_lot_beyond_its_balance()
    {
        StockRules.EnsureCanTake(1000m, 1000m, "Flour", "GM-1", "Warehouse");

        FluentActions.Invoking(() => StockRules.EnsureCanTake(1000m, 1000.5m, "Flour", "GM-1", "Warehouse"))
            .Should().Throw<BusinessRuleException>().WithMessage("Warehouse's card has 1,000 g of Flour, lot GM-1, so 1,000.5 g can't be taken from it.*");
    }

    [Test]
    public void The_pre_weigh_department_is_kept_in_use_and_every_other_location_is_primary_storage()
    {
        var preWeigh = new StockLocation { Id = StockLocation.PreWeighId, Name = " Pre-weigh room ", Store = StockStore.PreWeigh, IsActive = true };

        StockRules.EnsureValidLocation(preWeigh);

        preWeigh.Name.Should().Be("Pre-weigh room");
        FluentActions.Invoking(() => StockRules.EnsureValidLocation(new StockLocation { Id = 1, Name = "Pre-weigh", Store = StockStore.PreWeigh, IsActive = false }))
            .Should().Throw<BusinessRuleException>();
        FluentActions.Invoking(() => StockRules.EnsureValidLocation(new StockLocation { Id = 4, Name = "Second pre-weigh", Store = StockStore.PreWeigh }))
            .Should().Throw<BusinessRuleException>();
        FluentActions.Invoking(() => StockRules.EnsureValidLocation(new StockLocation { Name = " " })).Should().Throw<BusinessRuleException>();
    }

    [Test]
    public void A_lot_expires_soon_within_a_week_and_grams_read_in_what_theyre_bought_in()
    {
        var today = new DateOnly(2026, 12, 1);

        StockRules.UrgencyOf(today.AddDays(-1), today).Should().Be(LotUrgency.Expired);
        StockRules.UrgencyOf(today, today).Should().Be(LotUrgency.ExpiresSoon);
        StockRules.UrgencyOf(today.AddDays(StockRules.ExpiresSoonDays), today).Should().Be(LotUrgency.ExpiresSoon);
        StockRules.UrgencyOf(today.AddDays(StockRules.ExpiresSoonDays + 1), today).Should().Be(LotUrgency.InDate);
        StockRules.BuyText(50000m, "bag", 25000m).Should().Be("2 bags");
        StockRules.BuyText(25000m, "bag", 25000m).Should().Be("1 bag");
        StockRules.BuyText(1500m, null, 1m).Should().Be("1.5 kg");
        StockRules.CustodianOf(StockStore.PreWeigh).Should().Be(StaffRoles.DryStorekeeper | StaffRoles.WetStorekeeper);
    }
}
