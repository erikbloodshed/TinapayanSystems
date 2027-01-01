using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Tests.Rules;

public class StockRulesTests
{
    [Test]
    public void A_lot_on_no_card_is_taken_as_its_label_has_it_while_its_in_date()
    {
        var today = new DateOnly(2026, 12, 1);

        StockRules.TidyNewLot(" GM-1 ", today, today).Should().Be("GM-1", "a lot expiring today is in date today");
        FluentActions.Invoking(() => StockRules.TidyNewLot(" ", today, today)).Should().Throw<BusinessRuleException>().WithMessage("Give the lot's number*");
        FluentActions.Invoking(() => StockRules.TidyNewLot("GM-1", today.AddDays(-1), today)).Should().Throw<BusinessRuleException>().WithMessage("Lot GM-1 expired on 30 Nov 2026*");
        StockRules.ExpiryText(StockMovement.NoExpiry).Should().Be("No expiry");
    }

    [Test]
    public void A_loss_needs_grams_a_reason_and_QA_besides_whoever_posts_it()
    {
        var loss = new StockLoss(1, " GM-1 ", new DateOnly(2027, 1, 1), 500m, " Spilled ", "Pia Santos", "Carla Diaz");

        StockRules.TidyLoss(loss).Should().Be(loss with { Lot = "GM-1", Reason = "Spilled" });
        FluentActions.Invoking(() => StockRules.TidyLoss(loss with { Grams = 0m })).Should().Throw<BusinessRuleException>().WithMessage("Give the grams lost*");
        FluentActions.Invoking(() => StockRules.TidyLoss(loss with { Reason = " " })).Should().Throw<BusinessRuleException>().WithMessage("Specify why it was lost*");
        FluentActions.Invoking(() => StockRules.TidyLoss(loss with { ConfirmedBy = "pia santos" })).Should().Throw<BusinessRuleException>().WithMessage("QA initials a loss*");
    }

    [Test]
    public void Nothing_is_taken_from_a_lot_beyond_its_balance()
    {
        StockRules.EnsureCanTake(1000m, 1000m, "Flour", "GM-1", "Pre-weigh");

        FluentActions.Invoking(() => StockRules.EnsureCanTake(1000m, 1000.5m, "Flour", "GM-1", "Pre-weigh"))
            .Should().Throw<BusinessRuleException>().WithMessage("Pre-weigh's card has 1,000 g of Flour, lot GM-1, so 1,000.5 g cannot be taken from it.*");
    }

    [Test]
    public void A_lot_expires_soon_within_a_week()
    {
        var today = new DateOnly(2026, 12, 1);

        StockRules.UrgencyOf(today.AddDays(-1), today).Should().Be(LotUrgency.Expired);
        StockRules.UrgencyOf(today, today).Should().Be(LotUrgency.ExpiresSoon);
        StockRules.UrgencyOf(today.AddDays(StockRules.ExpiresSoonDays), today).Should().Be(LotUrgency.ExpiresSoon);
        StockRules.UrgencyOf(today.AddDays(StockRules.ExpiresSoonDays + 1), today).Should().Be(LotUrgency.InDate);
    }
}
