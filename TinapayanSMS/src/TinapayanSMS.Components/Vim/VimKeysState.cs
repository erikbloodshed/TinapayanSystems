using Tinapayan.Shared.Components.Vim;
using Tinapayan.Shared.Core.Interfaces;
using TinapayanSMS.Components.Pages.Settings;
using TinapayanSMS.Components.Printing;
using TinapayanSMS.Presentation.Settings;
using TinapayanSMS.Presentation.Shared;

namespace TinapayanSMS.Components.Vim;

/// <summary>
/// The app's Vim keys (VimKeysBase), its <c>:print</c> on whichever screen prints (IPrintScreen). While Settings is open no
/// screen is on show: its tabs have nothing the commands run on, and the record under it can't be seen.
/// </summary>
public sealed class VimKeysState(IViewStateStore viewState, PrintPreviews printDialog, SettingsSections settings)
    : VimKeysBase(() => KeyboardState.IsVimKeysSaved(viewState), VimCommands.Line)
{
    protected override object? Target => settings.Showing is null ? Screen : null;

    /// <summary>The address of <paramref name="screen"/>, as the activity bar's links have it.</summary>
    public static string UrlOf(AppScreen screen) => screen switch
    {
        AppScreen.SalesOrders => "sales-orders",
        AppScreen.Customers => "customers",
        AppScreen.Products => "products",
        AppScreen.Reports => "reports",
        _ => throw new ArgumentOutOfRangeException(nameof(screen), screen, null),
    };

    // One of the two dialogs can't open over the other: closing the first to make way would have Syncfusion put the cursor
    // back where that one found it, out of the one just opened.
    protected override VimCommandResult OpenSettings()
    {
        if (printDialog.IsShowing)
        {
            return new VimCommandResult("Close Print first.");
        }

        settings.Open();
        return new VimCommandResult();
    }

    protected override VimCommandResult Print(object? screen) =>
        settings.Showing is not null ? new("Close Settings first.") : base.Print(screen);
}
