using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Presentation.App;
using TinapayanRMS.Presentation.Printing;
using TinapayanRMS.Presentation.Settings;
using TinapayanRMS.Presentation.Tests.Fixtures;
using TinapayanRMS.Tests.Common.Fixtures;
using TinapayanRMS.UseCases.Settings;

namespace TinapayanRMS.Presentation.Tests.Settings;

/// <summary>
/// Settings' Printing page: loads what's saved, saves what's picked and puts it in use for the printouts at once, and says
/// how much of the paper each page prints on.
/// </summary>
[NotInParallel(DatabaseCollection.A)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.A)]
public class PrintingStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private (PrintingState State, PrintPage Page) CreateState()
    {
        var editor = new PrintSettingsEditor(new PrintSettingsRepository(CreateDbContextFactory()));
        var page = new PrintPage(editor, new MainWindowState(new InMemoryViewStateStore()));
        return (new PrintingState(editor, page, new LoggerConfiguration().CreateLogger()), page);
    }

    [Test]
    public Task Load_shows_A4_portrait_and_normal_margins_before_anything_is_saved() => UiThread.RunAsync(async () =>
    {
        var (state, _) = CreateState();
        state.EditingPaperSize = PaperSize.Legal;

        await state.LoadCommand.ExecuteAsync();

        (state.EditingPaperSize, state.EditingOrientation, state.EditingMargins)
            .Should().Be((PaperSize.A4, PaperOrientation.Portrait, PageMargins.Normal));
        state.PrintedAreaText.Should().Be("Printable area: 182 × 267 mm");
        state.PaperSizes.Select(p => p.Value).Should().Equal(
            "A4 (210 × 297 mm)", "Letter, short (8.5 × 11 in)", "Long (8.5 × 13 in)", "Legal (8.5 × 14 in)");
    });

    [Test]
    public Task Save_keeps_the_choices_puts_them_in_use_and_Load_reads_them_back() => UiThread.RunAsync(async () =>
    {
        var (state, page) = CreateState();
        await state.LoadCommand.ExecuteAsync();
        state.EditingPaperSize = PaperSize.LongBond;
        state.EditingOrientation = PaperOrientation.Landscape;
        state.EditingMargins = PageMargins.Narrow;

        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        state.SuccessMessage.Should().NotBeNull();
        page.Paper.Should().Be(new ApplicationCore.Rules.PageArea(330.2m, 215.9m), "the printouts use it without being read again");
        var (reloaded, _) = CreateState();
        await reloaded.LoadCommand.ExecuteAsync();
        (reloaded.EditingPaperSize, reloaded.EditingOrientation, reloaded.EditingMargins)
            .Should().Be((PaperSize.LongBond, PaperOrientation.Landscape, PageMargins.Narrow));
        reloaded.PrintedAreaText.Should().Be("Printable area: 314.2 × 195.9 mm");
    });

    [Test]
    public Task The_note_type_size_and_what_prints_are_saved_and_put_in_use() => UiThread.RunAsync(async () =>
    {
        var (state, page) = CreateState();
        await state.LoadCommand.ExecuteAsync();
        (state.PrintsUnitCosts, state.PrintsPercentages, state.PrintsFigures, state.PrintsPriceComparison)
            .Should().Be((true, true, true, true), "everything prints until something's left out");
        state.EditingFooterNote = " For internal use only ";
        state.EditingTypeSize = PrintTypeSize.Compact;
        state.PrintsUnitCosts = false;
        state.PrintsPriceComparison = false;

        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        state.EditingFooterNote.Should().Be("For internal use only", "the field shows the note as it is kept");
        page.Settings.FooterNote.Should().Be("For internal use only");
        page.TypeScale.Should().Be(0.9m);
        var (reloaded, _) = CreateState();
        await reloaded.LoadCommand.ExecuteAsync();
        (reloaded.EditingFooterNote, reloaded.EditingTypeSize).Should().Be(("For internal use only", PrintTypeSize.Compact));
        (reloaded.PrintsUnitCosts, reloaded.PrintsPercentages, reloaded.PrintsFigures, reloaded.PrintsPriceComparison)
            .Should().Be((false, true, true, false));
    });

    [Test]
    public Task The_printed_area_follows_each_pick_before_it_is_saved() => UiThread.RunAsync(async () =>
    {
        var (state, page) = CreateState();
        await state.LoadCommand.ExecuteAsync();
        List<string?> changed = [];
        state.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        state.EditingMargins = PageMargins.Wide;

        state.PrintedAreaText.Should().Be("Printable area: 170 × 255 mm");
        changed.Should().Contain(nameof(PrintingState.PrintedAreaText));
        page.PrintedArea.Should().Be(new ApplicationCore.Rules.PageArea(182m, 267m), "nothing is in use until it is saved");
    });
}
