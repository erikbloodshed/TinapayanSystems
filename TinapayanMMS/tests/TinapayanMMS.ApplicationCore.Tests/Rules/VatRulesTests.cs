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
        Enum.GetValues<VatType>().Should().OnlyContain(t => VatRules.TypeOf("VAT", VatRules.Words(t)) == t);
        VatRules.TypeOf("VAT", " inclusive ").Should().Be(VatType.Inclusive);
        VatRules.TypeOf("VAT", " ").Should().BeNull("it follows the supplier's scheme");
        var other = () => VatRules.TypeOf("VAT", "12%");
        other.Should().Throw<BusinessRuleException>().WithMessage("VAT is No VAT, VAT Inclusive or VAT Exclusive, not 12%.");
        await Task.CompletedTask;
    }

    [Test]
    public async Task A_suppliers_order_starts_as_their_last_one_with_any_VAT()
    {
        VatRules.StartOf(12m, true).Should().Be(VatType.Inclusive);
        VatRules.StartOf(12m, false).Should().Be(VatType.Exclusive);
        VatRules.StartOf(0m, true).Should().Be(VatType.NoVat, "they charge none");
        await Task.CompletedTask;
    }

    [Test]
    public async Task What_is_paid_has_the_VAT_in_it_and_the_order_gets_back_the_price_it_was_typed_at()
    {
        VatRules.Paid(1250m, VatType.Exclusive, 12m).Should().Be(1400m);
        VatRules.Paid(1400m, VatType.Inclusive, 12m).Should().Be(1400m);
        VatRules.Paid(1250m, VatType.NoVat, 0m).Should().Be(1250m);
        foreach (var typed in new[] { 52.75m, 33.33m, 0.05m, 1235.41m })
        {
            VatRules.Convert(VatRules.Paid(typed, VatType.Exclusive, 12m), VatType.Inclusive, VatType.Exclusive, 12m).Should().Be(typed);
        }

        await Task.CompletedTask;
    }

    [Test]
    public async Task VAT_is_added_at_the_suppliers_rate_else_at_the_first_in_use()
    {
        TaxingScheme[] all = [new() { Id = 1, Rate = 0m, IsActive = true }, new() { Id = 2, Rate = 12m, IsActive = true }, new() { Id = 3, Rate = 5m, IsActive = true }, new() { Id = 4, Rate = 8m, IsActive = false }];

        VatRules.AddedRate(3, all).Should().Be(5m);
        VatRules.AddedRate(1, all).Should().Be(12m, "theirs has none");
        VatRules.AddedRate(4, all).Should().Be(12m, "theirs is out of use");
        VatRules.AddedRate(null, all[..1]).Should().Be(0m);
        await Task.CompletedTask;
    }
}
