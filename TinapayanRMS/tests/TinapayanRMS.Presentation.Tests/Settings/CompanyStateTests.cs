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

/// <summary>Settings' Company page: the name it saves is the window's title's and the printouts', and Printing's settings stay.</summary>
[NotInParallel(DatabaseCollection.A)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.A)]
public class CompanyStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private (CompanyState Company, PrintingState Printing, PrintPage Page, MainWindowState Window) Create(InMemoryViewStateStore viewState)
    {
        var logger = new LoggerConfiguration().CreateLogger();
        var editor = new PrintSettingsEditor(new PrintSettingsRepository(CreateDbContextFactory()));
        var window = new MainWindowState(viewState);
        var page = new PrintPage(editor, window);
        return (new CompanyState(editor, page, logger), new PrintingState(editor, page, logger), page, window);
    }

    [Test]
    public Task Save_puts_the_name_in_the_windows_title_and_on_the_printouts_and_remembers_it_on_this_PC() => UiThread.RunAsync(async () =>
    {
        var viewState = new InMemoryViewStateStore();
        var (company, _, page, window) = Create(viewState);
        await company.LoadCommand.ExecuteAsync();
        (company.EditingName, window.Title).Should().Be(("Tinapayan Festival Bakeshoppe", "Tinapayan Festival Bakeshoppe — Recipe & Costing"));
        (company.EditingName, company.EditingAddress) = (" Riverside Bakery ", "12 Mabini Street");

        await company.SaveCommand.ExecuteAsync();

        company.ErrorMessage.Should().BeNull();
        window.Title.Should().Be("Riverside Bakery — Recipe & Costing");
        (page.Settings.BusinessName, page.Settings.BusinessAddress).Should().Be(("Riverside Bakery", "12 Mabini Street"));
        new MainWindowState(viewState).CompanyName.Should().Be("Riverside Bakery", "the title has it before anyone signs in");
    });

    [Test]
    public Task The_Company_and_Printing_pages_each_save_only_their_own_settings() => UiThread.RunAsync(async () =>
    {
        var (company, printing, _, _) = Create(new InMemoryViewStateStore());

        // Both open at once, as on two PCs.
        await company.LoadCommand.ExecuteAsync();
        await printing.LoadCommand.ExecuteAsync();
        (company.EditingName, company.EditingAddress) = ("Riverside Bakery", "12 Mabini Street");
        await company.SaveCommand.ExecuteAsync();
        (printing.EditingPaperSize, printing.EditingFooterNote) = (PaperSize.Legal, "For internal use only");
        await printing.SaveCommand.ExecuteAsync();
        company.EditingAddress = "14 Mabini Street";
        await company.SaveCommand.ExecuteAsync();

        var (_, _, page, window) = Create(new InMemoryViewStateStore());
        await page.RefreshAsync(Cancellation);
        (page.Settings.BusinessName, page.Settings.BusinessAddress, page.Settings.PaperSize, page.Settings.FooterNote)
            .Should().Be(("Riverside Bakery", "14 Mabini Street", PaperSize.Legal, "For internal use only"));
        window.CompanyName.Should().Be("Riverside Bakery", "another PC has it as it reads the settings");
    });
}
