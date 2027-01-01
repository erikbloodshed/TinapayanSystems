using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Tests.Rules;

public class ProductRuleRulesTests
{
    [Test]
    public void Blank_text_is_none_and_text_is_trimmed()
    {
        var rule = new ProductRule { HoldingTemperature = " 0–5 °C ", TransportNeeds = "  " };

        ProductRuleRules.EnsureValid(rule);

        rule.HoldingTemperature.Should().Be("0–5 °C");
        rule.TransportNeeds.Should().BeNull();
    }

    [Test]
    public void Hours_and_amounts_out_of_range_are_refused()
    {
        ((Action)(() => ProductRuleRules.EnsureValid(new ProductRule { MinimumNoticeHours = -1 }))).Should().Throw<BusinessRuleException>()
            .WithMessage("The minimum notice runs from 0 to 8784 hours, or leave it empty for none.");
        ((Action)(() => ProductRuleRules.EnsureValid(new ProductRule { MaxHoursToCustomer = 0 }))).Should().Throw<BusinessRuleException>()
            .WithMessage("The hours from production to the customer run from 1 to 8784, or leave it empty.");
        ((Action)(() => ProductRuleRules.EnsureValid(new ProductRule { DailyCapacity = 0m }))).Should().Throw<BusinessRuleException>()
            .WithMessage("What the business can make in a day must be more than 0, or leave it empty for no limit.");
        ((Action)(() => ProductRuleRules.EnsureValid(new ProductRule { MaxPerDay = -5m }))).Should().Throw<BusinessRuleException>()
            .WithMessage("QA's daily maximum must be more than 0, or leave it empty.");
        ((Action)(() => ProductRuleRules.EnsureValid(new ProductRule { StorageInstructions = new string('x', 301) }))).Should().Throw<BusinessRuleException>()
            .WithMessage("Keep the storage instructions to 300 characters.");
    }

    [Test]
    public void A_store_needs_a_name_that_fits()
    {
        var store = new Store { Name = "  Branch 2 " };

        StoreRules.EnsureValid(store);

        store.Name.Should().Be("Branch 2");
        ((Action)(() => StoreRules.EnsureValid(new Store { Name = " " }))).Should().Throw<BusinessRuleException>().WithMessage("Give the store a name.");
        ((Action)(() => StoreRules.EnsureValid(new Store { Name = new string('x', 61) }))).Should().Throw<BusinessRuleException>()
            .WithMessage("Keep the store's name to 60 characters.");
    }
}
