using System.Windows.Input;
using Tinapayan.Shared.Components.Vim;
using Tinapayan.Shared.Core.Interfaces;
using TinapayanRMS.Components.Pages.Settings;
using TinapayanRMS.Components.Printing;
using TinapayanRMS.Presentation.Products;
using TinapayanRMS.Presentation.Settings;
using TinapayanRMS.Presentation.Shared;

namespace TinapayanRMS.Components.Vim;

/// <summary>
/// The app's Vim keys (VimKeysBase). While Settings is open no screen is on show: its tabs have nothing the commands run on, and
/// the record under it can't be seen.
/// </summary>
public sealed class VimKeysState(IViewStateStore viewState, ProductsState products, PrintPreviews printDialog, SettingsSections settings)
    : VimKeysBase(() => KeyboardState.IsVimKeysSaved(viewState), VimCommands.Line)
{
    protected override object? Target => settings.Showing is null ? Screen : null;

    /// <summary>The address of <paramref name="screen"/>, as the activity bar's links have it.</summary>
    public static string UrlOf(AppScreen screen) => screen switch
    {
        AppScreen.RawMaterials => "raw-materials",
        AppScreen.SubRecipes => "sub-recipes",
        AppScreen.Products => "products",
        AppScreen.Reports => "reports",
        AppScreen.PriceSimulator => "price-simulator",
        _ => throw new ArgumentOutOfRangeException(nameof(screen), screen, null),
    };

    // One of the two dialogs can't open over the other: closing the first to make way would have Syncfusion put the cursor
    // back where that one found it, out of the one just opened.
    protected override VimCommandResult OpenSettings()
    {
        if (printDialog.Showing is not null)
        {
            return new VimCommandResult("Close Print first.");
        }

        settings.Open();
        return new VimCommandResult();
    }

    // Print the product of the Products tab showing, as its Print button does (which opens the Print dialog with that
    // choice); with no tab open there, the Print dialog with nothing ticked.
    protected override VimCommandResult Print(object? screen)
    {
        if (settings.Showing is not null)
        {
            return new VimCommandResult("Close Settings first.");
        }

        if (products.Form?.PrintCommand is { } print && print.CanExecute())
        {
            ((ICommand)print).Execute(null);
        }
        else
        {
            printDialog.ShowProducts();
        }

        return new VimCommandResult();
    }
}
