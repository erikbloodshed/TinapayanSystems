using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.ApplicationCore.Tests.Rules;

/// <summary>How prices stand to VAT (docs/adr/0051): none, on top, or in them already.</summary>
public class VatRulesTests
{
    [Test]
    public async Task VAT_in_the_prices_is_shown_and_not_added_and_VAT_on_top_is()
    {
        PricedLine[] lines = [new(4m, 1120m, 0m, false), new(1m, 1120m, 50m, true)];

        PurchaseOrderTotals.Of(lines, 12m, pricesIncludeTax: true).Should().Be(new OrderTotals(5600m, 560m, 540m, 5040m));
        PurchaseOrderTotals.Of(lines, 12m).Should().Be(new OrderTotals(5600m, 560m, 604.8m, 5644.8m));
        PurchaseOrderTotals.Of(lines, 0m, pricesIncludeTax: true).Should().Be(new OrderTotals(5600m, 560m, 0m, 5040m));
        await Task.CompletedTask;
    }

    [Test]
    public async Task A_price_moves_between_with_VAT_in_it_and_without_and_stays_to_and_from_No_VAT()
    {
        VatRules.Convert(1120m, VatType.Inclusive, VatType.Exclusive, 12m).Should().Be(1000m);
        VatRules.Convert(1000m, VatType.Exclusive, VatType.Inclusive, 12m).Should().Be(1120m);
        VatRules.Convert(100m, VatType.Inclusive, VatType.Exclusive, 12m).Should().Be(89.2857m, "to 4 decimals");
        VatRules.Convert(1000m, VatType.NoVat, VatType.Inclusive, 12m).Should().Be(1000m);
        VatRules.Convert(1000m, VatType.Inclusive, VatType.NoVat, 0m).Should().Be(1000m);
        await Task.CompletedTask;
    }

    [Test]
    public async Task A_type_reads_back_from_its_words_and_anything_else_is_refused()
    {
        VatRules.Types.Should().OnlyContain(t => VatRules.TypeOf("VAT", VatRules.Words(t)) == t);
        VatRules.TypeOf("VAT", " inclusive ").Should().Be(VatType.Inclusive);
        VatRules.TypeOf("VAT", " ").Should().BeNull("it follows the supplier's scheme");
        var other = () => VatRules.TypeOf("VAT", "12%");
        other.Should().Throw<BusinessRuleException>().WithMessage("VAT is No VAT, VAT Inclusive or VAT Exclusive, not 12%.");
        await Task.CompletedTask;
    }

    [Test]
    public async Task A_suppliers_order_starts_as_most_of_what_they_last_priced_is()
    {
        var (before, last) = (new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 9));
        SupplierItem[] catalog =
        [
            new() { VatType = VatType.Exclusive, PricedOn = before }, new() { VatType = VatType.Exclusive, PricedOn = before },
            new() { VatType = VatType.Inclusive, PricedOn = last }, new() { VatType = null, PricedOn = last },
        ];

        VatRules.StartOf(12m, catalog).Should().Be(VatType.Inclusive);
        VatRules.StartOf(12m, catalog[..2]).Should().Be(VatType.Exclusive);
        VatRules.StartOf(12m, []).Should().Be(VatType.Exclusive, "nothing says");
        VatRules.StartOf(0m, catalog).Should().Be(VatType.NoVat, "they charge none");
        await Task.CompletedTask;
    }
}
