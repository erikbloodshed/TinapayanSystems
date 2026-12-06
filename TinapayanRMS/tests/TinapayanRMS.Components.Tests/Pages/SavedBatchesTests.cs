using AwesomeAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Components.Pages.Batches;
using TinapayanRMS.Components.Tests.Fixtures;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Presentation.Batches;
using TinapayanRMS.UseCases.Batches;

namespace TinapayanRMS.Components.Tests.Pages;

/// <summary>
/// Batches' tabs, and its Saved tab drawn over its state, the batches read from memory: the list, the form with its shares,
/// the layout with each share's extras, a tick, and a visit let go.
/// </summary>
public class SavedBatchesTests
{
    private static readonly Kit Dry = new() { Id = 1, Name = "Dry", SortOrder = 1 };

    private static readonly BatchSource SweetDough = new(10, "Sweet Dough", "Dough", 1, [new("Flour", 600m, Dry.Id, 1), new("Yeast", 10m, null, 2)]);

    private static readonly BatchMember Pandesal = new(new RecordRef(RecordKind.Products, 1), "Pandesal");
    private static readonly BatchMember UbePandesal = new(new RecordRef(RecordKind.Products, 2), "Ube Pandesal");
    private static readonly BatchMember UbeRoll = new(new RecordRef(RecordKind.Products, 3), "Ube Roll");

    private static readonly SavedBatch Morning = new(7, "Morning Dough", SweetDough, 2m, DateTime.Now, [Pandesal, UbePandesal]);

    private static readonly ProductionBatchesRead Read = new(
        [Morning],
        [new BatchRecipe(SweetDough, [new RecipeUse(Pandesal, 7, "Morning Dough"), new RecipeUse(UbePandesal, 7, "Morning Dough"), new RecipeUse(UbeRoll, null, null)])],
        [
            new BatchUse("Pandesal", 10, []) { Owner = Pandesal.Owner },
            new BatchUse("Ube Pandesal", 10, [new("Ube Flavour", 20m, Dry.Id, 3)]) { Owner = UbePandesal.Owner },
            new BatchUse("Ube Roll", 10, []) { Owner = UbeRoll.Owner },
        ],
        [Dry]);

    private static BunitContext NewContext()
    {
        var context = AppServices.NewContext();
        context.Services.AddSingleton<IProductionBatchQueries>(new ReadFromMemory());
        context.Services.AddSingleton<IBatchQueries>(new NoWorkedOutBatches());
        return context;
    }

    [Test]
    public async Task The_page_has_a_Worked_Out_tab_and_a_Saved_tab()
    {
        await using var context = NewContext().RenderingAsTheWebView();

        var page = context.Render<Batches>();

        await page.WaitForAssertionAsync(() => page.FindAll(".batches-tabs .e-tab-text").Select(t => t.TextContent).Should().Equal("Worked Out", "Saved"));
    }

    [Test]
    public async Task It_lists_the_saved_batches_and_shows_the_first_with_its_shares_and_kits()
    {
        await using var context = NewContext();

        var page = context.Render<SavedBatches>();

        await page.WaitForAssertionAsync(() => page.FindAll(".saved-batch-table tbody tr").Should().HaveCount(1));
        page.Find(".saved-batch-table tbody tr.selected").TextContent.Should().Contain("Morning Dough").And.Contain("Sweet Dough");
        page.Find(".batch-kits .section-header").TextContent.Should().Be("Morning Dough");
        page.Find(".saved-batch-form .field-value").TextContent.Should().Be("Sweet Dough", "a saved batch's recipe is fixed");
        page.FindAll(".member-choices tbody tr td:nth-child(2)").Select(c => c.TextContent).Should().Equal("Pandesal", "Ube Pandesal", "Ube Roll");
        page.FindAll(".member-choices input").Select(i => i.HasAttribute("checked")).Should().Equal(true, true, false);
        page.FindAll(".kit-heading").Select(k => k.TextContent.Trim()).Should().StartWith(["Dry", "Sweet Dough"]);
        page.Find(".share-heading").TextContent.Should().StartWith("Ube Pandesal").And.Contain("of Sweet Dough taken");
        page.FindAll(".kit-lines")[0].TextContent.Should().Contain("Flour").And.Contain(1200m.ToString("N1", System.Globalization.CultureInfo.CurrentCulture));
        page.Find(".batch-kits button.e-primary").HasAttribute("disabled").Should().BeTrue("nothing has changed, so Save isn't offered");
    }

    [Test]
    public async Task A_tick_is_a_change_Save_is_offered_for()
    {
        await using var context = NewContext();
        var page = context.Render<SavedBatches>();
        await page.WaitForAssertionAsync(() => page.FindAll(".member-choices input").Should().HaveCount(3));

        await page.FindAll(".member-choices input")[2].ChangeAsync(new ChangeEventArgs { Value = true });

        page.FindAll(".member-choices input").Select(i => i.HasAttribute("checked")).Should().Equal(true, true, true);
        page.Find(".batch-kits button.e-primary").HasAttribute("disabled").Should().BeFalse();
        context.Services.GetRequiredService<SavedBatchesState>().HasUnsavedChanges.Should().BeTrue();
    }

    [Test]
    public async Task A_visit_is_let_go_though_its_state_lives_on()
    {
        await using var context = NewContext();

        var left = context.ShowAndLeave<SavedBatches>();

        left.IsCollected().Should().BeTrue("the screen state outlives every visit to its screen, and must hold on to none of them");
    }

    private sealed class ReadFromMemory : IProductionBatchQueries
    {
        public Task<ProductionBatchesRead> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(Read);
    }

    private sealed class NoWorkedOutBatches : IBatchQueries
    {
        public Task<BatchesRead> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(new BatchesRead([], [Dry]));
    }
}
