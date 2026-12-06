using AwesomeAssertions;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Presentation.Batches;

namespace TinapayanRMS.Presentation.Tests.Batches;

/// <summary>KitMoves.Named: the kit <c>:move</c> names, by its name, the start of it, or "own".</summary>
public class KitMovesTests
{
    private static readonly Kit[] Kits =
    [
        new() { Id = 1, Name = "Dry", SortOrder = 1 },
        new() { Id = 2, Name = "Dough Kit", SortOrder = 2 },
        new() { Id = 3, Name = "Wet", SortOrder = 3 },
    ];

    private static readonly Batch SweetDough = new("10|", new BatchSource(10, "Sweet Dough", "Dough", 1, []), "Sweet Dough", ["Pandesal"], [], 0);

    [Test]
    [Arguments("Dry", 1)]
    [Arguments("dough kit", 2)]
    [Arguments("  WET ", 3)]
    [Arguments("dou", 2)]
    [Arguments("w", 3)]
    public void A_kit_is_named_by_its_name_whatever_the_case_or_the_only_one_starting_so(string typed, int id)
    {
        var kit = KitMoves.Named(typed, Kits, SweetDough, out var error);

        error.Should().BeNull();
        kit!.Id.Should().Be(id);
    }

    [Test]
    [Arguments("own")]
    [Arguments("Own")]
    [Arguments("sweet dough")]
    public void Own_or_the_sub_recipe_s_name_is_the_batch_s_own_kit(string typed)
    {
        var kit = KitMoves.Named(typed, Kits, SweetDough, out var error);

        error.Should().BeNull();
        kit.Should().BeNull();
    }

    [Test]
    public void A_start_two_kits_share_names_both()
    {
        KitMoves.Named("d", Kits, SweetDough, out var error).Should().BeNull();

        error.Should().Be("“d” could be Dry or Dough Kit.");
    }

    [Test]
    public void No_kit_named_so_says_how_to_name_the_batch_s_own()
    {
        KitMoves.Named("main", Kits, SweetDough, out var error).Should().BeNull();

        error.Should().Be("No kit is named “main”. Type “own” for Sweet Dough's own kit.");
    }
}
