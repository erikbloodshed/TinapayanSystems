using AwesomeAssertions;
using TinapayanBMS.ApplicationCore.Planning;
using TinapayanBMS.ApplicationCore.Rms;

namespace TinapayanBMS.ApplicationCore.Tests.Planning;

/// <summary>
/// The mixing sheet as RMS's Mixing Sheet names it, from the copy's records (PlanningData.From): what TinapayanRMS's
/// RecipeApiTests and ProductionPlanViewModelTests check of its names, batches and notes.
/// </summary>
public class PlanSheetBuilderTests
{
    private const int Flour = 1, Water = 2, Ube = 3, Egg = 4, Milk = 5, Custard = 50;
    private const int SweetDough = 10, TartFilling = 20, CustardBase = 30;
    private const int UbeRoll = 100, CheeseRoll = 101, EggTart = 102;

    private static readonly RmsPlanLine[] SweetDoughLines = [new(Flour, "Flour", 600m), new(Water, "Water", 400m)];

    private static PlanningData Business() => PlanningData.From(
        [
            new(UbeRoll, "Ube Roll", "Bread", "Production", false, 1),
            new(CheeseRoll, "Cheese Roll", "Bread", "Production", false, 1),
            new(EggTart, "Egg Tart", "Pastry", "Production", false, 1),
        ],
        [
            // Both rolls link the Sweet Dough at 25 g a piece (40 a batch); the ube one puts 100 g of ube in each batch.
            new(UbeRoll, 1, [], [new(SweetDough, "Dough", "Sweet Dough", "Dough", "WeightPerPiece", 25m, SweetDoughLines, [new(Ube, "Ube Flavour", 100m)])]),
            new(CheeseRoll, 1, [], [new(SweetDough, "Dough", "Sweet Dough", "Dough", "WeightPerPiece", 25m, SweetDoughLines, [])]),

            // The tart's own filling, 1,000 g of custard at 50 g a piece.
            new(EggTart, 1, [], [new(TartFilling, "Filling", null, "Filling", "WeightPerPiece", 50m, [new(Custard, "Custard", 1000m)], [])]),
        ],
        [
            new(Flour, "Flour", 1, "Flour", "Purchased"),
            new(Water, "Water", 2, "Liquids", "Purchased"),
            new(Ube, "Ube Flavour", 3, "Flavours", "Purchased"),
            new(Egg, "Egg", 4, "Dairy", "Purchased"),
            new(Milk, "Milk", 4, "Dairy", "Purchased"),
            new(Custard, "Custard", 9, "In-House", "Made", WeightLossPercent: 0m, SubAssemblyId: CustardBase),
        ],
        [new(Custard, Egg, 100m, false), new(Custard, Milk, 300m, false)]);

    [Test]
    public void A_linked_dough_is_named_for_itself_and_a_products_own_section_for_the_product_and_its_tab()
    {
        var sheet = PlanSheetBuilder.Build([(CheeseRoll, 30m), (EggTart, 20m)], Business());

        sheet.Mixes.Select(m => (m.Name, m.Role, m.For, m.Batches)).Should().Equal(
            ("Egg Tart Filling", "Filling", "Egg Tart 20 pcs", 1m),
            ("Sweet Dough", "Dough", "Cheese Roll 30 pcs", 1m));
        sheet.Mixes[1].LinesPerBatch.Should().Equal(new SheetLine(Flour, "Flour", 600m), new SheetLine(Water, "Water", 400m));
        sheet.Notes.Should().BeEmpty();
    }

    [Test]
    public void A_products_own_add_ins_make_a_mix_of_their_own_named_with_them()
    {
        var sheet = PlanSheetBuilder.Build([(UbeRoll, 30m), (CheeseRoll, 30m)], Business());

        sheet.Mixes.Select(m => m.Name).Should().Equal("Sweet Dough", "Sweet Dough + Ube Flavour");
        sheet.Mixes[1].LinesPerBatch.Should().EndWith(new SheetLine(Ube, "Ube Flavour", 100m));
        sheet.Mixes[1].BatchWeight.Should().Be(1100m);
    }

    [Test]
    public void A_made_ingredient_is_prepared_from_its_bom_scaled_to_the_grams_the_mixes_take()
    {
        var sheet = PlanSheetBuilder.Build([(EggTart, 20m)], Business());

        var custard = sheet.Prepared.Should().ContainSingle().Subject;
        custard.Should().Match<SheetPrepared>(p => p.IngredientId == Custard && p.SubAssemblyId == CustardBase && p.Name == "Custard" && p.Grams == 1000m);
        custard.Lines.Should().Equal(new SheetLine(Egg, "Egg", 250m), new SheetLine(Milk, "Milk", 750m));
    }

    [Test]
    public void A_mix_says_what_its_batches_make_spare_and_offers_it_to_the_plan()
    {
        // 30 rolls from a 40-piece batch leave 10 spare, which can go into the plan with no more mixing.
        var sheet = PlanSheetBuilder.Build([(CheeseRoll, 30m), (EggTart, 15m)], Business());

        var dough = sheet.Mixes.Single(m => m.Name == "Sweet Dough");
        dough.Spare.Should().Be("10 pcs");
        sheet.SpareUses.Select(s => s.Text).Should().Contain("10 Cheese Roll");
    }

    [Test]
    public void What_it_couldnt_work_out_is_said_in_a_sentence()
    {
        var data = PlanningData.From(
            [new(1, "Pandesal", null, "Production", false, 1)],
            [new(1, 1, [], [new(SweetDough, "Dough", "Sweet Dough", "Dough", "WeightPerPiece", 0m, SweetDoughLines, [])])],
            [],
            []);

        var sheet = PlanSheetBuilder.Build([(1, 10m), (99, 5m)], data);

        sheet.Mixes.Should().BeEmpty();
        sheet.Notes.Should().Equal(
            "Pandesal: its Dough has no weight per piece or yield yet, so it is not planned.",
            "A product in the plan no longer exists, so it is not planned.");
    }

    [Test]
    public void A_piece_size_this_app_doesnt_know_is_taken_as_none()
    {
        var data = PlanningData.From(
            [new(1, "Pandesal", null, "Production", false, 1)],
            [new(1, 1, [], [new(SweetDough, "Dough", "Sweet Dough", "Dough", "PerTray", 12m, SweetDoughLines, [])])],
            [],
            []);

        PlanSheetBuilder.Build([(1, 10m)], data).Notes.Should().ContainSingle().Which.Should().Contain("no weight per piece or yield");
    }

    [Test]
    public void Half_batches_round_each_mix_up_to_the_next_half()
    {
        var sheet = PlanSheetBuilder.Build([(CheeseRoll, 50m)], Business(), halfBatches: true);

        sheet.Mixes.Single().Batches.Should().Be(1.5m, "50 pieces of a 40-piece batch are 1.25 batches");
    }

    /// <summary>Pandesal, 25 g a piece of a 1,000 g flour dough (40 a batch), in a bag each, at a worked-out 10.00 with 12% VAT.</summary>
    private static PlanningData Priced() => PlanningData.From(
        [new(1, "Pandesal", "Bread", "Production", false, 1)],
        [
            new(
                1,
                1,
                [],
                [new(SweetDough, "Dough", "Sweet Dough", "Dough", "WeightPerPiece", 25m, [new(Flour, "Flour", 1000m)], [])],
                3m,
                [new(50, 1m)],
                false,
                new(null, 10m, 12m, 6m)),
        ],
        [new(Flour, "Flour", 1, "Flour", "Purchased")],
        [],
        [new(Flour, "Flour", "Ingredient", "g", 0.05m, "sack", 25000m, 1250m), new(50, "Pandesal Bag", "Packaging", "pc", 1.5m, "pack", 100m, 150m)]);

    [Test]
    public void The_requisition_buys_ingredients_then_packaging_in_whole_purchase_units()
    {
        // 60 pieces take 1.5 batches, so 2: 2,000 g of flour, and a bag each.
        var sheet = PlanSheetBuilder.Build([(1, 60m)], Priced());

        sheet.Requisition.Should().Equal(
            new RequisitionRow(Flour, "Flour", "Ingredient", 2000m, "g", 1m, "sack", 100m, 1250m),
            new RequisitionRow(50, "Pandesal Bag", "Packaging", 60m, "pc", 1m, "pack", 90m, 150m));
        sheet.TotalCost.Should().Be(190m);
        sheet.TotalBuyCost.Should().Be(1400m);
    }

    [Test]
    public void A_lines_sales_are_at_its_worked_out_price_with_no_current_price_and_say_so()
    {
        var money = PlanSheetBuilder.MoneyOf([(1, 60m), (99, 5m)], Priced());

        // 600.00 with VAT is 535.71 before it; 60 at a base cost of 6.00 cost 360.00.
        money.Lines[0]!.Sales.Should().Be(600m);
        money.Lines[0]!.Profit.Should().BeApproximately(175.7143m, 0.0001m);
        money.Lines[1].Should().BeNull("the copy has no product 99");
        money.MarginPercent.Should().BeApproximately(32.8m, 0.01m);
        money.Note.Should().Be("No Current Price for Pandesal, so its sales are at the selling price its costing works out.");
    }

    [Test]
    public void Nothing_planned_is_an_empty_sheet()
    {
        PlanSheetBuilder.Build([], Business()).Should().BeSameAs(PlanSheet.Empty);
    }
}
