using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Tests.Rules;

public class PurchaseRulesTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 8, 0, 0);

    [Test]
    public void A_shortfall_is_bought_in_whole_buy_units_costed_from_RMS_and_whats_on_a_purchase_already_is_left_out()
    {
        var requirement = new MaterialRequirement
        {
            Lines =
            [
                new() { RmsMaterialId = 1, MaterialName = "Flour", RequiredGrams = 60000m, PreWeighCounted = 0m, PrimaryCounted = 8000m },
                new() { RmsMaterialId = 2, MaterialName = "Salt", RequiredGrams = 1500m, PreWeighCounted = 0m, PrimaryCounted = 0m },
                new() { RmsMaterialId = 3, MaterialName = "Sugar", RequiredGrams = 5000m, PreWeighCounted = 0m, PrimaryCounted = 6000m },
                new() { RmsMaterialId = 4, MaterialName = "Cream", RequiredGrams = 1000m, PreWeighCounted = 0m, PrimaryCounted = 0m, PurchaseNumber = "PO-2026-0001" },
            ],
        };
        var materials = new Dictionary<int, StockMaterial>
        {
            [1] = new(1, "Flour", "Flour", "bag", 25000m, 1250m),
            [2] = new(2, "Salt", "Seasoning", null, 1m),
        };

        var drafts = PurchaseRules.Drafts(requirement, materials);

        drafts.Select(d => (d.MaterialName, d.Grams, d.BuyText, d.EstimatedCost)).Should().Equal(
            ("Flour", 75000m, "3 bags", 3750m),
            ("Salt", 1500m, "1.5 kg", null));
    }

    [Test]
    public void A_purchase_is_approved_by_someone_other_than_its_raiser_before_its_ordered()
    {
        var purchase = new Purchase { Number = "PO-2026-0001", RaisedBy = "Pia Santos", EstimatedCost = 3750m };

        PurchaseRules.StepOf(purchase).Should().Be(PurchaseStep.ToApprove);
        PurchaseRules.EnsureCanDecide(purchase, true, "Uma Lim", null);
        FluentActions.Invoking(() => PurchaseRules.EnsureCanDecide(purchase, true, "pia santos", null))
            .Should().Throw<BusinessRuleException>().WithMessage("pia santos raised PO-2026-0001*");
        FluentActions.Invoking(() => PurchaseRules.EnsureCanDecide(purchase, false, "Uma Lim", " "))
            .Should().Throw<BusinessRuleException>().WithMessage("Say why it's declined*");
        FluentActions.Invoking(() => PurchaseRules.EnsureCanOrder(purchase, 3750m))
            .Should().Throw<BusinessRuleException>().WithMessage("PO-2026-0001 is to approve: only an approved purchase is placed.");

        purchase.Approved = true;
        PurchaseRules.StepOf(purchase).Should().Be(PurchaseStep.ToOrder);
        PurchaseRules.IsAboveApproved(purchase, 3750m).Should().BeFalse();
        PurchaseRules.IsAboveApproved(purchase, 3750.01m).Should().BeTrue();
        purchase.OrderedAt = Now;
        PurchaseRules.StepOf(purchase).Should().Be(PurchaseStep.Ordered);
        PurchaseRules.StepOf(new Purchase { Approved = false }).Should().Be(PurchaseStep.Declined);
    }

    [Test]
    public void A_purchase_needs_a_supplier_lines_and_a_date_still_to_come()
    {
        Purchase Raised(string supplier, DateOnly neededBy, int lines = 1) => new()
        {
            RaisedAt = Now, Supplier = supplier, NeededBy = neededBy,
            Lines = [.. Enumerable.Range(1, lines).Select(i => new PurchaseLine { RmsMaterialId = i, MaterialName = "Flour", Grams = 1000m })],
        };

        PurchaseRules.EnsureValid(Raised(" Golden Mills ", new DateOnly(2026, 12, 1)));
        FluentActions.Invoking(() => PurchaseRules.EnsureValid(Raised(" ", new DateOnly(2026, 12, 4)))).Should().Throw<BusinessRuleException>().WithMessage("Name the supplier*");
        FluentActions.Invoking(() => PurchaseRules.EnsureValid(Raised("Golden Mills", new DateOnly(2026, 11, 30)))).Should().Throw<BusinessRuleException>().WithMessage("The date it must arrive by has passed*");
        FluentActions.Invoking(() => PurchaseRules.EnsureValid(Raised("Golden Mills", new DateOnly(2026, 12, 4), 0))).Should().Throw<BusinessRuleException>().WithMessage("There's nothing short to buy*");
    }
}
