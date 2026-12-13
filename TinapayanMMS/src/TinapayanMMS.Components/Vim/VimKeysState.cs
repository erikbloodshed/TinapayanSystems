using Tinapayan.Shared.Components.Vim;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.Components.Pages.Settings;
using TinapayanMMS.Components.Printing;
using TinapayanMMS.Presentation.Settings;
using TinapayanMMS.Presentation.Shared;

namespace TinapayanMMS.Components.Vim;

/// <summary>
/// The app's Vim keys (VimKeysBase), its <c>:print</c> the slip of the form open. While Settings is open no screen is on show:
/// its tabs have nothing the commands run on, and the record under it can't be seen.
/// </summary>
public sealed class VimKeysState(IViewStateStore viewState, SettingsSections settings, PrintPreviews printDialog)
    : VimKeysBase(() => KeyboardState.IsVimKeysSaved(viewState), VimCommands.Line)
{
    protected override object? Target => settings.Showing is null ? Screen : null;

    /// <summary>The address of <paramref name="screen"/>, as the activity bar's links have it.</summary>
    public static string UrlOf(AppScreen screen) => screen switch
    {
        AppScreen.Items => "items",
        AppScreen.Suppliers => "suppliers",
        AppScreen.PurchaseOrders => "purchase-orders",
        AppScreen.Receiving => "receiving",
        AppScreen.Requisitions => "requisitions",
        AppScreen.Returns => "returns",
        AppScreen.StockControl => "stock-control",
        AppScreen.Reports => "reports",
        _ => throw new ArgumentOutOfRangeException(nameof(screen), screen, null),
    };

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
            return new VimCommandResult("There's no form open to print here.");
        }

        printDialog.Show(choices);
        return new VimCommandResult();
    }
}
