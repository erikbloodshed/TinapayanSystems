using System.Windows.Input;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Components.Pages.Settings;
using TinapayanRMS.Components.Printing;
using TinapayanRMS.Presentation.Products;
using TinapayanRMS.Presentation.Settings;
using TinapayanRMS.Presentation.Shared;

namespace TinapayanRMS.Components.Vim;

/// <summary>What running a command line came to: somewhere to go, the cheat sheet to show, or something to say.</summary>
public sealed record VimCommandResult(string? Message = null, string? Url = null, bool Help = false);

/// <summary>
/// The Vim keys for one page the window loads: whether they're on (the Windows user's choice, kept with the view state
/// and changed in Settings → Keyboard), and the screen on show, which the command line's <c>:w</c>, <c>:new</c>, <c>:delete</c>,
/// <c>:e name</c>, <c>:revert</c> and <c>:move kit</c> run on: each screen says it's
/// showing (ScreenBase) and that it's gone. A screen state shown over another (the Print dialog's products, over Products)
/// is on show until it goes, and then the one under it is again. While Settings is open none is: its tabs have nothing these
/// commands run on, and the record under it can't be seen.
/// </summary>
public sealed class VimKeysState(IViewStateStore viewState, ProductsState products, PrintPreviews printDialog, SettingsSections settings)
{
    private readonly List<object> _shown = [];
    private bool? _isOn;

    /// <summary>Raised when the keys are turned on or off in Settings.</summary>
    public event Action? Changed;

    public bool IsOn => _isOn ??= KeyboardState.IsVimKeysSaved(viewState);

    /// <summary>The state of the screen on show, the latest shown of those still up; null between screens.</summary>
    public object? Screen => _shown.Count > 0 ? _shown[^1] : null;

    public void Set(bool isOn)
    {
        _isOn = isOn;
        Changed?.Invoke();
    }

    public void Show(object screen)
    {
        _shown.Remove(screen);
        _shown.Add(screen);
    }

    public void Hide(object screen) => _shown.Remove(screen);

    /// <summary>
    /// Runs what's typed after <c>:</c>. Each command runs the screen's own command, as its button does, so it asks and
    /// checks and saves exactly as a click would; a screen goes into the address for the browser to open.
    /// </summary>
    public VimCommandResult Run(string line)
    {
        if (VimCommandLine.Parse(line, out var error) is not { } command)
        {
            return new VimCommandResult(error);
        }

        var shown = settings.Showing is null ? Screen : null;
        var screen = shown as IRecordScreen;
        return command.Kind switch
        {
            VimCommandKind.Print => Print(),
            VimCommandKind.Screen => new VimCommandResult(Url: UrlOf(command.Screen)),
            VimCommandKind.Settings => OpenSettings(),
            VimCommandKind.Help => new VimCommandResult(Help: true),
            VimCommandKind.Revert => Execute((shown as IRevertScreen)?.RevertCommand, "Revert isn't on this screen.", "There's nothing to revert."),
            VimCommandKind.Move => Move(shown as IKitMoveScreen, command.Text),
            VimCommandKind.Save => Execute(screen?.SaveCommand, "There's nothing to save on this screen.", "There's nothing to save."),
            VimCommandKind.New => Execute(screen?.NewCommand, "There's nothing to start here.", "A new one can't be started now."),
            VimCommandKind.Delete => Execute(screen?.DeleteCommand, "There's nothing to delete on this screen.", "There's nothing to delete."),
            VimCommandKind.Open when screen is null => new VimCommandResult("There's no list to open from on this screen."),
            VimCommandKind.Open => screen.OpenByName(command.Text) ? new VimCommandResult() : new VimCommandResult($"Nothing on this screen is named “{command.Text}”."),
            _ => new VimCommandResult(),
        };
    }

    /// <summary>The address of <paramref name="screen"/>, as the activity bar's links have it.</summary>
    public static string UrlOf(AppScreen screen) => screen switch
    {
        AppScreen.RawMaterials => "raw-materials",
        AppScreen.SubRecipes => "sub-recipes",
        AppScreen.Products => "products",
        AppScreen.Reports => "reports",
        AppScreen.PriceSimulator => "price-simulator",
        AppScreen.Batches => "batches",
        _ => throw new ArgumentOutOfRangeException(nameof(screen), screen, null),
    };

    // One of the two dialogs can't open over the other: closing the first to make way would have Syncfusion put the cursor
    // back where that one found it, out of the one just opened.
    private VimCommandResult OpenSettings()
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
    private VimCommandResult Print()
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

    // :move kit: the kit picked in Move to, then Move, as its button does; nothing picked when nothing's ticked.
    private static VimCommandResult Move(IKitMoveScreen? screen, string kit)
    {
        if (screen is null)
        {
            return new VimCommandResult("There's nothing to move on this screen.");
        }

        if (!screen.MoveCommand.CanExecute())
        {
            return new VimCommandResult("Tick the lines to move first.");
        }

        return screen.PickMoveTarget(kit) is { } error ? new VimCommandResult(error) : Execute(screen.MoveCommand, string.Empty, string.Empty);
    }

    /// <summary>Runs <paramref name="command"/> as its button does, errors and all going where they always go.</summary>
    private static VimCommandResult Execute(ICommand? command, string missing, string unavailable)
    {
        if (command is null)
        {
            return new VimCommandResult(missing);
        }

        if (!command.CanExecute(null))
        {
            return new VimCommandResult(unavailable);
        }

        command.Execute(null);
        return new VimCommandResult();
    }
}
