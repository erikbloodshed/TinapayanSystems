using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Tests.Rules;

public class BatchSheetRulesTests
{
    [Test]
    public void A_sheet_for_each_whole_batch_naming_the_orders_that_take_the_mixs_products_then_one_for_each_made_ingredient()
    {
        MixToIssue[] mixes =
        [
            new(10, "Pandesal Dough", 2.4m, "Pandesal 320 pcs", [1]),
            new(11, "Cheese Filling", 1m, "Cheese Roll 60 pcs", [2]),
        ];
        OrderServed[] orders = [new("SO-1", [1]), new("R-7", [1, 2])];

        PreparedToIssue[] prepared = [new(500, 12, "Custard", 1234.5m)];

        var drafts = BatchSheetRules.Drafts(mixes, prepared, orders);

        drafts.Select(d => (d.RmsSubAssemblyId, d.BatchNumber, d.BatchCount, d.OrdersServed)).Should().Equal(
            (10, 1, 3, "SO-1, R-7"), (10, 2, 3, "SO-1, R-7"), (10, 3, 3, "SO-1, R-7"), (11, 1, 1, "R-7"), (12, 1, 1, "SO-1, R-7"));
        drafts[^1].Should().Match<BatchSheet>(d => d.IsMadeIngredient && d.RmsIngredientId == 500 && d.MixName == "Custard");
        drafts.Take(4).Should().OnlyContain(d => !d.IsMadeIngredient);
        drafts[0].ForText.Should().Be("Pandesal 320 pcs");
    }


    [Test]
    public void The_plain_mixes_sheets_come_before_those_with_an_allergen_each_keeping_its_allergens_and_recipe_version()
    {
        MixToIssue[] mixes =
        [
            new(10, "Cheese Filling", 1m, "Cheese Roll 60 pcs", [2], ["Milk"], "Cheese Roll v4"),
            new(11, "Pandesal Dough", 1m, "Pandesal 320 pcs", [1], [], "Pandesal v2"),
        ];

        var drafts = BatchSheetRules.Drafts(mixes, [new PreparedToIssue(500, 12, "Custard", 800m, ["Egg", "Milk"])], []);

        drafts.Select(d => (d.MixName, d.Allergens, d.RecipeVersion)).Should().Equal(
            ("Pandesal Dough", "", "Pandesal v2"), ("Cheese Filling", "Milk", "Cheese Roll v4"), ("Custard", "Egg, Milk", ""));
    }
    [Test]
    public void Sheets_come_only_from_an_approved_schedule_once_a_revision()
    {
        var draft = new SavedPlan { ScheduleNumber = "PS-2026-0001" };
        var approved = new SavedPlan { ScheduleNumber = "PS-2026-0001", ApprovedAt = new DateTime(2026, 11, 30, 10, 0, 0) };
        BatchSheet[] sheets = [new()];

        ((Action)(() => BatchSheetRules.EnsureCanIssue(draft, sheets, false))).Should().Throw<BusinessRuleException>()
            .WithMessage("Batch Sheets are issued from an approved Production Schedule: have it approved first.");
        ((Action)(() => BatchSheetRules.EnsureCanIssue(approved, sheets, true))).Should().Throw<BusinessRuleException>()
            .WithMessage("PS-2026-0001's Batch Sheets are issued already*");
        ((Action)(() => BatchSheetRules.EnsureCanIssue(approved, [], false))).Should().Throw<BusinessRuleException>()
            .WithMessage("The schedule has no mixes to weigh, so there are no Batch Sheets to issue.");
        ((Action)(() => BatchSheetRules.EnsureCanIssue(approved, sheets, false))).Should().NotThrow();
    }
}
