using AwesomeAssertions;
using Serilog;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.UseCases.QuickFind;

namespace TinapayanMMS.Presentation.Tests.App;

/// <summary>Find (Ctrl+K): items and suppliers by name, forms by number, best first.</summary>
public class QuickFindStateTests
{
    private static readonly FoundRecord[] Records =
    [
        new("items/1", "Cheese Ensaymada Mix", "Item", "C1"),
        new("items/2", "Bread Flour", "Item", "F1"),
        new("items/3", "Flour, All-Purpose", "Item", "F2"),
        new("suppliers/1", "Crème Mills", "Supplier", null),
        new("purchase-orders/7", "PO-2026-0007", "Purchase order", "Crème Mills"),
        new("requisitions/4", "MIS-2026-0002", "Release", "PS-2026-0012"),
    ];

    [Test]
    public async Task Every_word_is_matched_ignoring_case_and_accents_with_the_closest_first()
    {
        QuickFindState.Match(Records, " flour ").Select(r => r.Address).Should().Equal(["items/3", "items/2"], "starts with it, then a word starts with it");
        QuickFindState.Match(Records, "creme").Select(r => r.Address).Should().Equal("suppliers/1");
        QuickFindState.Match(Records, "2026-0007").Select(r => r.Address).Should().Equal("purchase-orders/7");
        QuickFindState.Match(Records, "mis-2026").Single().Address.Should().Be("requisitions/4", "a release opens with its requisition");
        QuickFindState.Match(Records, "   ").Should().BeEmpty();
        await Task.CompletedTask;
    }

    [Test]
    public async Task Nothing_typed_or_nothing_found_says_so()
    {
        var find = new QuickFindState(new Stand(), new LoggerConfiguration().CreateLogger());
        await find.LoadCommand.ExecuteAsync();

        var empty = find.ResultsNote;
        find.Query = "flour";
        var found = (find.Results.Count, find.SelectedResult?.Address, find.ResultsNote);
        find.Query = "zzz";

        empty.Should().Be("Type part of a name, or of a form's number.");
        found.Should().Be((2, "items/3", (string?)null));
        (find.Results.Count, find.SelectedResult).Should().Be((0, null));
        find.ResultsNote.Should().Be("No item, supplier or form is named or numbered anything like \"zzz\".");
    }

    private sealed class Stand : IQuickFindQueries
    {
        public Task<IReadOnlyList<FoundRecord>> ReadAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<FoundRecord>>(Records);
    }
}
