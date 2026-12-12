using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Tests.Rules;

public class StockAdjustmentRulesTests
{
    private static readonly DateTime At = new(2026, 12, 1, 9, 0, 0);

    [Test]
    public void A_request_goes_from_raised_to_investigated_to_decided_to_posted()
    {
        var sar = new StockAdjustment { Number = "SAR-2026-0001", RaisedBy = "Pia Santos", CardGrams = 25000m, CountedGrams = 24000m };

        StockAdjustmentRules.StepOf(sar).Should().Be(AdjustmentStep.ToInvestigate);
        sar.InvestigatedAt = At;
        StockAdjustmentRules.StepOf(sar).Should().Be(AdjustmentStep.ToDecide);
        sar.Approved = true;
        StockAdjustmentRules.StepOf(sar).Should().Be(AdjustmentStep.ToPost);
        sar.PostedAt = At;
        StockAdjustmentRules.StepOf(sar).Should().Be(AdjustmentStep.Posted);
        StockAdjustmentRules.StepOf(new StockAdjustment { InvestigatedAt = At, Approved = false }).Should().Be(AdjustmentStep.Declined);
        StockAdjustmentRules.DifferenceOf(sar).Should().Be(-1000m);
        FluentActions.Invoking(() => StockAdjustmentRules.EnsureAt(sar, AdjustmentStep.ToPost))
            .Should().Throw<BusinessRuleException>().WithMessage("SAR-2026-0001 is posted, so that can't be done to it now.");
    }

    [Test]
    public void A_request_needs_a_count_unlike_the_card_and_its_cause()
    {
        StockAdjustmentRules.EnsureCanRaise(1000m, 0m);
        FluentActions.Invoking(() => StockAdjustmentRules.EnsureCanRaise(1000m, 1000m)).Should().Throw<BusinessRuleException>().WithMessage("The count is what the card has*");
        FluentActions.Invoking(() => StockAdjustmentRules.EnsureCanRaise(1000m, -1m)).Should().Throw<BusinessRuleException>();
        StockAdjustmentRules.TidyCause(" A loss not recorded ").Should().Be("A loss not recorded");
        FluentActions.Invoking(() => StockAdjustmentRules.TidyCause(" ")).Should().Throw<BusinessRuleException>().WithMessage("Write down the cause found*");
    }

    [Test]
    public void No_one_decides_a_request_they_raised_or_investigated()
    {
        var sar = new StockAdjustment { Number = "SAR-2026-0001", RaisedBy = "Pia Santos", InvestigatedBy = "Ana Reyes", InvestigatedAt = At };

        StockAdjustmentRules.EnsureCanDecide(sar, "Uma Lim");
        FluentActions.Invoking(() => StockAdjustmentRules.EnsureCanDecide(sar, "pia santos"))
            .Should().Throw<BusinessRuleException>().WithMessage("pia santos raised or investigated SAR-2026-0001*");
        FluentActions.Invoking(() => StockAdjustmentRules.EnsureCanDecide(sar, "Ana Reyes")).Should().Throw<BusinessRuleException>();
    }
}
