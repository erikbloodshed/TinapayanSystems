using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Components.Printing;
using TinapayanBMS.Components.Tests.Fixtures;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;
using TinapayanBMS.Presentation.Printing;

namespace TinapayanBMS.Components.Tests.Printing;

/// <summary>
/// A recorded session's printouts, as the WPF app's PackPrintLayoutTests had them: the weighing sheet's mixes and groups,
/// with a whole batch's and a half batch's grams and the packs they make, and the labels, 21 to a page; both on Settings
/// → Printing's page, with the business's heading.
/// </summary>
public class SessionPrintoutsTests
{
    private static readonly DateTime Weighed = new(2026, 11, 2, 5, 30, 0);

    [Test]
    public async Task The_weighing_sheet_has_each_mixs_groups_with_a_batchs_and_a_half_batchs_grams_and_their_packs()
    {
        await using var context = AppServices.NewContext();
        var session = Session(1.5m);

        var sheet = context.Render<WeighingSheet>(parameters => parameters.Add(p => p.Session, session));

        sheet.Find("h1").TextContent.Should().Be("Weighing Sheet: Pandesal × 100");
        sheet.Find(".print-title p").TextContent.Should().Be("Weighed Mon 2 Nov 2026, 5:30 AM · packs #41 to #44");
        sheet.Find("h2").TextContent.Should().Be("Pandesal Dough · Dough · 1½ batches");
        sheet.FindAll("h3").Select(h => h.TextContent).Should().Equal(
            "Main Pack #41 · ½ batch #43 · keeps",
            "Wet Pack #42 · ½ batch #44 · use by Mon 2 Nov, 5:30 PM");
        var main = sheet.FindAll("table")[0];
        main.QuerySelectorAll("th").Select(th => th.TextContent).Should().Equal("Ingredient", "Per Batch (g)", "½ Batch (g)");
        main.QuerySelectorAll("tbody td").Select(td => td.TextContent).Should().Equal("Flour", "1,000", "500");
        main.QuerySelectorAll("tfoot td").Select(td => td.TextContent).Should().Equal("Total", "1,000", "500");
    }

    [Test]
    public async Task The_labels_are_21_to_a_page_each_with_its_number_grams_mix_batch_group_and_use_by()
    {
        await using var context = AppServices.NewContext();
        var session = Session(11m);

        var labels = context.Render<LabelSheet>(parameters => parameters.Add(p => p.Session, session));

        labels.FindAll(".print-sheet").Select(s => s.QuerySelectorAll(".print-label").Length).Should().Equal(21, 1);
        var wet = labels.FindAll(".print-label")[1];
        wet.QuerySelector(".print-label-number")!.TextContent.Should().Be("#42");
        wet.QuerySelector(".print-label-grams")!.TextContent.Should().Be("600 g");
        wet.QuerySelector(".print-label-mix")!.TextContent.Should().Be("Pandesal Dough");
        wet.TextContent.Should().Contain("Batch 1 of 11 · Wet");
        wet.QuerySelector(".print-label-use-by")!.TextContent.Should().Be("Use by Mon 2 Nov, 5:30 PM");
        labels.FindAll(".print-label")[0].QuerySelector(".print-label-use-by")!.TextContent.Should().Be("Keeps");
    }

    [Test]
    public async Task A_printout_is_on_Settings_paper_and_starts_with_the_business_heading()
    {
        await using var context = AppServices.NewContext();
        context.Services.GetRequiredService<PrintPage>().Use(new PrintSettings
        {
            PaperSize = PaperSize.Letter, Margins = PageMargins.Narrow, BusinessName = "Tinapayan Festival Bakeshoppe", FooterNote = "Weigh twice",
        });

        var sheet = context.Render<WeighingSheet>(parameters => parameters.Add(p => p.Session, Session(1m)));

        sheet.Find(".print-business-name").TextContent.Should().Be("Tinapayan Festival Bakeshoppe");
        sheet.Find("style").TextContent.Should().StartWith("@page { size: 215.9mm 279.4mm; margin: 8mm 8mm").And.Contain("\"Weigh twice\"");
        sheet.Find(".print-document").GetAttribute("style").Should().Contain("--printed-height: ");
    }

    [Test]
    public void A_session_prints_its_weighing_sheet_first_then_its_labels()
    {
        SessionPrintouts.For(Session(1m)).Select(c => (c.Label, c.FileName)).Should().Equal(
            ("Weighing Sheet", "Pandesal × 100 Weighing Sheet 2026-11-02"),
            ("Labels", "Pandesal × 100 Labels 2026-11-02"));
        PrintPane.PdfFileNameOf("Pandesal × 100: Labels / 2026").Should().Be("Pandesal × 100  Labels   2026.pdf");
    }

    /// <summary>Pandesal Dough in <paramref name="batches"/> (Main, which keeps, and a 12-hour Wet), numbered from #41.</summary>
    private static PrepSession Session(decimal batches)
    {
        var main = new ComponentGroup { Id = 1, Name = "Main", SortOrder = 0 };
        var wet = new ComponentGroup { Id = 2, Name = "Wet", SortOrder = 1, UseByHours = 12 };
        WeighLine flour = new(1, "Flour", 1000m), water = new(2, "Water", 600m);
        var packs = PackRules.PacksFor(new WorksheetMix(10, "Pandesal Dough", "Dough", batches, [flour, water]), [new(main, [flour]), new(wet, [water])], Weighed);
        var id = 41;
        foreach (var pack in packs)
        {
            pack.Id = id++;
        }

        return new PrepSession { PreparedAt = Weighed, Source = PrepSource.Product, SourceDescription = "Pandesal × 100", Packs = [.. packs] };
    }
}
