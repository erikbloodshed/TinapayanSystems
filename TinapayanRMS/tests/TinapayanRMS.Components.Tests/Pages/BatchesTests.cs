using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Components.Pages.Batches;
using TinapayanRMS.Components.Tests.Fixtures;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.UseCases.Batches;

namespace TinapayanRMS.Components.Tests.Pages;

/// <summary>The Batches screen drawn over its state, its batches read from memory: the list, a batch's kits, and a visit let go.</summary>
public class BatchesTests
{
    private static readonly Kit Dry = new() { Id = 1, Name = "Dry", SortOrder = 1 };

    private static readonly BatchSource SweetDough = new(10, "Sweet Dough", "Dough", 1, [new("Flour", 600m, Dry.Id, 1), new("Yeast", 10m, null, 2)]);

    private static readonly BatchesRead Read = new(
        [
            new Batch("10|", SweetDough, "Sweet Dough", ["Ensaymada", "Pandesal"], SweetDough.Lines, 0),
            new Batch("10|i3=20", SweetDough, "Sweet Dough + Ube Flavour", ["Ube Pandesal"], [.. SweetDough.Lines, new("Ube Flavour", 20m, null, 3)], 1),
        ],
        [Dry]);

    private static BunitContext NewContext()
    {
        var context = AppServices.NewContext();
        context.Services.AddSingleton<IBatchQueries>(new ReadFromMemory());
        return context;
    }

    [Test]
    public async Task It_lists_the_batches_and_lays_the_first_out_in_its_kits()
    {
        await using var context = NewContext();

        var page = context.Render<WorkedOutBatches>();

        await page.WaitForAssertionAsync(() => page.FindAll(".batch-table tbody tr").Should().HaveCount(2));
        page.FindAll(".batch-table tbody tr td:first-child").Select(c => c.TextContent).Should().Equal("Sweet Dough", "Sweet Dough + Ube Flavour");
        page.Find(".batch-table tbody tr.selected").TextContent.Should().Contain("Sweet Dough");
        page.FindAll(".kit-name").Select(k => k.TextContent).Should().Equal("Dry", "Sweet Dough");
    }

    [Test]
    public async Task A_batch_picked_shows_its_kits_with_its_add_in_in_the_batch_s_own()
    {
        await using var context = NewContext();
        var page = context.Render<WorkedOutBatches>();
        await page.WaitForAssertionAsync(() => page.FindAll(".batch-table tbody tr").Should().HaveCount(2));

        await page.FindAll(".batch-table tbody tr")[1].ClickAsync(new Microsoft.AspNetCore.Components.Web.MouseEventArgs());

        page.Find(".batch-kits .section-header").TextContent.Should().Be("Sweet Dough + Ube Flavour");
        page.FindAll(".kit-lines")[1].TextContent.Should().Contain("Yeast").And.Contain("Ube Flavour");
    }

    [Test]
    public async Task Each_line_has_a_kit_picker_showing_its_kit_or_the_batch_s_own()
    {
        await using var context = NewContext();
        var page = context.Render<WorkedOutBatches>();
        await page.WaitForAssertionAsync(() => page.FindAll(".batch-table tbody tr").Should().HaveCount(2));

        var pickers = page.FindAll(".kit-lines tbody .deferred-pick input");

        pickers.Select(p => (p.GetAttribute("value"), p.GetAttribute("placeholder"))).Should().Equal(("Dry", "Own kit"), ("", "Own kit"));
        page.FindAll(".kit-lines thead th").Select(h => h.TextContent).Should().EndWith("Kit");
        page.Find(".kit-lines tbody .deferred-pick").GetAttribute("data-title").Should().EndWith("the batch's own kit, Sweet Dough.");
    }

    [Test]
    public async Task A_kit_s_heading_ticks_its_lines_and_Move_counts_them()
    {
        await using var context = NewContext();
        var page = context.Render<WorkedOutBatches>();
        await page.WaitForAssertionAsync(() => page.FindAll(".batch-table tbody tr").Should().HaveCount(2));
        page.Find(".kit-move .caption").TextContent.Should().Be("Tick the lines to move.");
        page.Find(".kit-move button").HasAttribute("disabled").Should().BeTrue("nothing is ticked");

        await page.FindAll(".kit-heading .kit-tick")[1].ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = true });

        page.FindAll(".kit-lines tbody .cell-check input").Select(i => i.HasAttribute("checked")).Should().Equal(false, true);
        page.FindAll(".kit-heading .kit-tick").Select(i => i.HasAttribute("checked")).Should().Equal(false, true);
        page.Find(".kit-move .caption").TextContent.Should().Be("1 ticked");
        page.Find(".kit-move button").HasAttribute("disabled").Should().BeFalse();

        await page.Find(".kit-lines tbody .cell-check input").ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = true });

        page.Find(".kit-move .caption").TextContent.Should().Be("2 ticked");
    }

    [Test]
    public async Task A_visit_is_let_go_though_its_state_lives_on()
    {
        await using var context = NewContext();

        var left = context.ShowAndLeave<WorkedOutBatches>();

        left.IsCollected().Should().BeTrue("the screen state outlives every visit to its screen, and must hold on to none of them");
    }

    private sealed class ReadFromMemory : IBatchQueries
    {
        public Task<BatchesRead> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(Read);
    }
}
