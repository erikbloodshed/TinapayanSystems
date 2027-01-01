using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.Printing;
using TinapayanMMS.Presentation.Settings;
using TinapayanMMS.Presentation.Tests.Fixtures;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Presentation.Tests.Settings;

/// <summary>Settings' Company page: the name it saves is the window's title's and the printouts', and Printing's settings stay.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class CompanyStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static (CompanyState Company, PrintingState Printing, PrintPage Page, MainWindowState Window) Create(
        IPrintSettingsEditor editor, InMemoryViewStateStore viewState)
    {
        var logger = new LoggerConfiguration().CreateLogger();
        var window = new MainWindowState(viewState);
        var page = new PrintPage(editor, window);
        return (new CompanyState(editor, page, logger), new PrintingState(editor, page, logger), page, window);
    }

    [Test]
    public Task Save_puts_the_name_in_the_windows_title_and_on_the_printouts_and_remembers_it_on_this_PC() => UiThread.RunAsync(async () =>
    {
        using var services = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        var editor = UseCase<IPrintSettingsEditor>(services);
        var viewState = new InMemoryViewStateStore();
        var (company, _, page, window) = Create(editor, viewState);
        await company.LoadCommand.ExecuteAsync();
        (company.EditingName, window.Title).Should().Be(("Tinapayan Festival Bakeshoppe", "Tinapayan Festival Bakeshoppe — Materials Management"));
        (company.EditingName, company.EditingAddress) = (" Riverside Bakery ", "12 Mabini Street");

        await company.SaveCommand.ExecuteAsync();

        company.ErrorMessage.Should().BeNull();
        window.Title.Should().Be("Riverside Bakery — Materials Management");
        (page.Settings.BusinessName, page.Settings.BusinessAddress).Should().Be(("Riverside Bakery", "12 Mabini Street"));
        new MainWindowState(viewState).CompanyName.Should().Be("Riverside Bakery", "the title has it before anyone signs in");
    });

    [Test]
    public Task The_Company_and_Printing_pages_each_save_only_their_own_settings() => UiThread.RunAsync(async () =>
    {
        using var services = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        var editor = UseCase<IPrintSettingsEditor>(services);
        var (company, printing, _, _) = Create(editor, new InMemoryViewStateStore());

        // Both open at once, as on two PCs.
        await company.LoadCommand.ExecuteAsync();
        await printing.LoadCommand.ExecuteAsync();
        (company.EditingName, company.EditingAddress) = ("Riverside Bakery", "12 Mabini Street");
        await company.SaveCommand.ExecuteAsync();
        (printing.EditingPaperSize, printing.EditingFooterNote) = (PaperSize.Legal, "For internal use only");
        await printing.SaveCommand.ExecuteAsync();
        company.EditingAddress = "14 Mabini Street";
        await company.SaveCommand.ExecuteAsync();

        var (_, _, page, window) = Create(editor, new InMemoryViewStateStore());
        await page.RefreshAsync(Cancellation);
        (page.Settings.BusinessName, page.Settings.BusinessAddress, page.Settings.PaperSize, page.Settings.FooterNote)
            .Should().Be(("Riverside Bakery", "14 Mabini Street", PaperSize.Legal, "For internal use only"));
        window.CompanyName.Should().Be("Riverside Bakery", "another PC has it as it reads the settings");
    });
}
