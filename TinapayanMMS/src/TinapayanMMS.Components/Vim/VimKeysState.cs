using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Vim;
using Tinapayan.Shared.Components.Workspace;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Components.Settings;
using TinapayanMMS.Components.Printing;
using TinapayanMMS.Presentation.Reports;
using TinapayanMMS.Presentation.Settings;
using TinapayanMMS.Presentation.Shared;

namespace TinapayanMMS.Components.Vim;

/// <summary>
/// The app's Vim keys (VimKeysBase), its <c>:print</c> the slip of the form open. While Settings is open no screen is on show:
/// its tabs have nothing the commands run on, and the record under it can't be seen.
/// </summary>
public sealed class VimKeysState(IViewStateStore viewState, SettingsSections settings, PrintPreviews printDialog, IServiceProvider services, Serilog.ILogger logger)
    : VimKeysBase(() => KeyboardState.IsVimKeysSaved(viewState), VimCommands.Line)
{
    protected override object? Target => settings.Showing is null ? Screen : null;

    /// <summary>The address of <paramref name="screen"/>, or of the first it stands for: each is one the Menu lists, as a tab shows only those.</summary>
    public static string UrlOf(AppScreen screen) => screen switch
    {
        AppScreen.Items => "items",
        AppScreen.Suppliers => "suppliers",
        AppScreen.PurchaseOrders => "purchase-orders",
        AppScreen.MaterialTransfers => "material-transfers",
        AppScreen.Returns => "returns",
        AppScreen.StockControl => "stock-control/wastage",
        AppScreen.Reports => $"reports/{ReportsState.Reports[0].Name}",
        _ => throw new ArgumentOutOfRangeException(nameof(screen), screen, null),
    };

    // As the Menu opens it: in the tab showing, whose unsaved changes are asked about first.
    protected override VimCommandResult OpenScreen(string url)
    {
        services.GetRequiredService<WorkspaceState>().OpenAsync(url).Forget(logger);
        return new VimCommandResult();
    }

    protected override VimCommandResult OpenSettings()
    {
        settings.Open();
        return new VimCommandResult();
    }

    // Print the form open, as its Print button does: the Print dialog on its slip.
    protected override VimCommandResult Print(object? screen)
    {
        var choices = FormPrints.Of((screen as IShownForm)?.ShownForm, DateTime.Now);
        if (choices.Count == 0)
        {
            return new VimCommandResult("There is no form open to print here.");
        }

        printDialog.Show(choices);
        return new VimCommandResult();
    }
}
