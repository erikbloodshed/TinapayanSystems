using AwesomeAssertions;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.ApplicationCore.Tests.Rules;

public class BatchRulesTests
{
    private static readonly Kit Main = new() { Id = 1, Name = "Main", SortOrder = 0 };
    private static readonly Kit Dry = new() { Id = 2, Name = "Dry", SortOrder = 1 };
    private static readonly Kit Wet = new() { Id = 3, Name = "Wet", SortOrder = 2 };

    /// <summary>Each kit as "Dry: Flour, Sugar", the batch's own as "Own: ...", in the order KitsOf gives them.</summary>
    private static List<string> KitsOf(params (string Line, int? KitId)[] lines) =>
        [.. BatchRules.KitsOf(lines, l => l.KitId, [Wet, Main, Dry]).Select(g => $"{g.Kit?.Name ?? "Own"}: {string.Join(", ", g.Lines.Select(l => l.Line))}")];

    [Test]
    public void Lines_go_in_their_kits_in_the_kits_order_and_the_rest_in_the_batch_s_own_last() =>
        KitsOf(("Yeast", null), ("Milk", 3), ("Flour", 2), ("Sugar", 2), ("Butter", 1))
            .Should().Equal("Main: Butter", "Dry: Flour, Sugar", "Wet: Milk", "Own: Yeast");

    [Test]
    public void Kits_with_no_lines_are_left_out_and_a_batch_with_none_named_is_all_its_own_kit()
    {
        KitsOf(("Flour", null), ("Sugar", null)).Should().Equal("Own: Flour, Sugar");
        KitsOf().Should().BeEmpty();
    }

    [Test]
    public void A_line_naming_a_kit_that_isn_t_there_goes_in_the_batch_s_own() =>
        KitsOf(("Flour", 2), ("Sugar", 99)).Should().Equal("Dry: Flour", "Own: Sugar");
}
