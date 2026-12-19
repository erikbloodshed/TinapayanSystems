using AwesomeAssertions;
using TinapayanMMS.ApplicationCore.Rules;

namespace TinapayanMMS.ApplicationCore.Tests.Rules;

/// <summary>Stock's rules that need no database: what a shortfall and a posting below 0 say (docs/adr/0022, 0049).</summary>
public class StockRulesTests
{
    [Test]
    public async Task A_shortfall_names_the_item_and_place()
    {
        StockRules.ShortText("Flour", "Warehouse/A1", 10m, 10.5m, "kg")
            .Should().Be("Only 10 kg of Flour is at Warehouse/A1, short of the 10.5 kg it would take.");
        await Task.CompletedTask;
    }

    [Test]
    public async Task A_line_below_zero_says_what_is_left_after_it()
    {
        StockRules.BelowZeroLine("Flour", "Warehouse/A1", 10m, 10.5m, "kg")
            .Should().Be("Flour at Warehouse/A1: 10 kg on hand, 10.5 kg going out, leaving -0.5 kg.");
        StockRules.BelowZeroLine("Sugar", "Warehouse", 0m, 25m, "kg")
            .Should().Be("Sugar at Warehouse: 0 kg on hand, 25 kg going out, leaving -25 kg.");
        await Task.CompletedTask;
    }

    [Test]
    public async Task Nothing_below_zero_warns_of_nothing_so_the_form_asks_its_own_question_alone()
    {
        StockRules.BelowZeroWarning([]).Should().BeEmpty();
        await Task.CompletedTask;
    }

    [Test]
    public async Task One_place_below_zero_is_warned_of_in_its_own_words_and_several_are_counted()
    {
        var one = StockRules.BelowZeroWarning(["Flour at Warehouse/A1: 10 kg on hand, 10.5 kg going out, leaving -0.5 kg."]);
        var two = StockRules.BelowZeroWarning(["Flour at Warehouse/A1: a.", "Sugar at Warehouse: b."]);

        one.Should().StartWith("This takes stock below 0. Flour at Warehouse/A1: 10 kg on hand").And.EndWith(Environment.NewLine + Environment.NewLine);
        two.Should().StartWith("This takes 2 places below 0." + Environment.NewLine)
            .And.Contain("Flour at Warehouse/A1: a." + Environment.NewLine + "Sugar at Warehouse: b.")
            .And.EndWith(Environment.NewLine + Environment.NewLine);
        await Task.CompletedTask;
    }
}
