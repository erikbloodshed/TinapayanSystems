using System.Windows.Input;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanBMS.Presentation.App;
using TinapayanBMS.Presentation.Settings;
using TinapayanBMS.Presentation.Shared;

namespace TinapayanBMS.Components.Vim;

/// <summary>What running a command line came to: somewhere to go, the cheat sheet to show, or something to say.</summary>
public sealed record VimCommandResult(string? Message = null, string? Url = null, bool Help = false);

/// <summary>
/// The Vim keys for one page the window loads: whether they're on (the Windows user's choice, kept with the view state
/// and changed in Settings → Keyboard), and the screen on show, which the command line's <c>:w</c>, <c>:new</c>, <c>:delete</c>,
/// <c>:e name</c> and <c>:print</c> run on: each screen says it's showing (ScreenBase) and that it's gone. A
/// screen state shown over another is on show until it goes, and then the one under it is again. As TinapayanRMS's, with
/// TinapayanBMS's screens, its <c>:sync</c> and its <c>:print</c> on whichever screen prints (IPrintScreen), and without RMS's
/// <c>:revert</c>, which only its Products form had.
/// </summary>
public sealed class VimKeysState(IViewStateStore viewState, SyncState sync)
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

        var screen = Screen as IRecordScreen;
        return command.Kind switch
        {
            VimCommandKind.Print => Execute((Screen as IPrintScreen)?.PrintCommand, "There's nothing to print on this screen.", "There's nothing to print yet."),
            VimCommandKind.Sync => Execute(sync.SyncCommand, "Sync isn't here.", "A sync is running already."),
            VimCommandKind.Screen => new VimCommandResult(Url: UrlOf(command.Screen)),
            VimCommandKind.Settings => new VimCommandResult(Url: UrlOf(AppScreen.Settings)),
            VimCommandKind.Help => new VimCommandResult(Help: true),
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
        AppScreen.Orders => "orders",
        AppScreen.StandingOrders => "standing-orders",
        AppScreen.Prepare => "prepare",
        AppScreen.BatchSheets => "batch-sheets",
        AppScreen.DailyChecks => "daily-checks",
        AppScreen.Stock => "stock",
        AppScreen.Plan => "plan",
        AppScreen.Packs => "packs",
        AppScreen.Batches => "batches",
        AppScreen.Mixes => "mixes",
        AppScreen.Groups => "groups",
        AppScreen.Products => "products",
        _ => "settings",
    };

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
