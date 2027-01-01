using Tinapayan.Shared.Presentation.Settings;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.Printing;
using TinapayanMMS.UseCases.Settings;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Settings;

/// <summary>
/// Settings' Company page: the company's name, address and logo, kept with how printouts are laid out (PrintSettings), whose
/// heading they are. Save puts them in use at once, the window's title too (PrintPage), and leaves the Printing page's alone.
/// Kept by MMS Server for every PC. Saving needs Settings' Edit right.
/// </summary>
public sealed class CompanyState(IPrintSettingsEditor editor, PrintPage page, ILogger logger) : CompanyFormState(logger)
{
    protected override string DefaultName => MainWindowState.DefaultCompanyName;

    protected override async Task<CompanyDetails> GetAsync() => Of(await editor.GetAsync(CancellationToken.None));

    protected override async Task<CompanyDetails> KeepAsync(CompanyDetails company)
    {
        // The Printing page's settings as they're saved now, which it or another PC may have changed since this page was read.
        var settings = await editor.GetAsync(CancellationToken.None);
        await editor.SaveAsync(
            settings with { BusinessName = company.Name, BusinessAddress = company.Address, Logo = company.Logo, LogoContentType = company.LogoContentType },
            CancellationToken.None);
        var kept = await editor.GetAsync(CancellationToken.None);
        page.Use(kept);
        return Of(kept);
    }

    protected override void EnsureLogoSize(long bytes) => PrintRules.EnsureLogoSize(bytes);

    protected override string LogoContentTypeOf(byte[] picture) => PrintRules.LogoContentTypeOf(picture);

    private static CompanyDetails Of(PrintSettingsDetail settings) =>
        new(settings.BusinessName, settings.BusinessAddress, settings.Logo, settings.LogoContentType);
}
