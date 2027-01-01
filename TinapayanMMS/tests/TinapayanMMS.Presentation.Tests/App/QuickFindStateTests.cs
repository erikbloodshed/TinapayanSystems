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
        new("material-transfers/4", "MT-2026-0002", "Material transfer", "Production"),
    ];

    [Test]
    public async Task Every_word_is_matched_ignoring_case_and_accents_with_the_closest_first()
    {
        QuickFindState.Match(Records, " flour ").Select(r => r.Address).Should().Equal(["items/3", "items/2"], "starts with it, then a word starts with it");
        QuickFindState.Match(Records, "creme").Select(r => r.Address).Should().Equal("suppliers/1");
        QuickFindState.Match(Records, "2026-0007").Select(r => r.Address).Should().Equal("purchase-orders/7");
        QuickFindState.Match(Records, "mt-2026").Single().Address.Should().Be("material-transfers/4");
        QuickFindState.Match(Records, "   ").Should().BeEmpty();
        await Task.CompletedTask;
    }

    [Test]
    public async Task A_screen_is_found_by_its_name_among_the_records()
    {
        var find = new QuickFindState(new Stand(), new LoggerConfiguration().CreateLogger()) { Screens = [new("reports/low-stock", "Low Stock", "Screen", "Reports")] };
        await find.LoadCommand.ExecuteAsync();

        find.Query = "low";

        find.Results.Select(r => r.Address).Should().Contain("reports/low-stock");
    }

    [Test]
    [Arguments("order list")]
    [Arguments("Purchase Orders")]
    [Arguments("orders")]
    public void One_with_another_name_is_found_by_either(string query)
    {
        FoundRecord[] screens = [new("home", "Home", "Screen", "General"), new("purchase-orders", "Purchase Order List", "Screen", "Purchasing") { OtherName = "Purchase Orders" }];

        QuickFindState.Match(screens, query).Select(r => r.Address).Should().Equal("purchase-orders");
    }

    [Test]
    public void One_with_another_name_goes_by_the_better_of_the_two()
    {
        FoundRecord[] records =
        [
            new("reports/purchase-order-status", "Purchase Orders by Status", "Screen", "Reports"),
            new("purchase-orders", "Purchase Order List", "Screen", "Purchasing") { OtherName = "Purchase Orders" },
        ];

        QuickFindState.Match(records, "purchase orders").Select(r => r.Address).Should().Equal(["purchase-orders", "reports/purchase-order-status"], "it is exactly it");
        QuickFindState.Match(records, "purchase order list").Select(r => r.Address).Should().Equal("purchase-orders");
    }

    [Test]
    public async Task Nothing_found_says_so_and_nothing_typed_says_nothing()
    {
        var find = new QuickFindState(new Stand(), new LoggerConfiguration().CreateLogger());
        await find.LoadCommand.ExecuteAsync();

        var empty = find.ResultsNote;
        find.Query = "flour";
        var found = (find.Results.Count, find.SelectedResult?.Address, find.ResultsNote);
        find.Query = "zzz";

        empty.Should().BeNull();
        found.Should().Be((2, "items/3", (string?)null));
        (find.Results.Count, find.SelectedResult).Should().Be((0, null));
        find.ResultsNote.Should().Be("No matches for \"zzz\".");
    }

    private sealed class Stand : IQuickFindQueries
    {
        public Task<IReadOnlyList<FoundRecord>> ReadAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<FoundRecord>>(Records);
    }
}
