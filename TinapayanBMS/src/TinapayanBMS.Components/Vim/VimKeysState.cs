using Tinapayan.Shared.Components.Vim;
using Tinapayan.Shared.Core.Interfaces;
using TinapayanBMS.Presentation.App;
using TinapayanBMS.Presentation.Settings;
using TinapayanBMS.Presentation.Shared;

namespace TinapayanBMS.Components.Vim;

/// <summary>
/// The app's Vim keys (VimKeysBase), with its <c>:sync</c> and its <c>:print</c> on whichever screen prints (IPrintScreen).
/// Settings is a screen of its own here.
/// </summary>
public sealed class VimKeysState(IViewStateStore viewState, SyncState sync)
    : VimKeysBase(() => KeyboardState.IsVimKeysSaved(viewState), VimCommands.Line)
{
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

    protected override VimCommandResult OpenSettings() => new(Url: UrlOf(AppScreen.Settings));

    protected override VimCommandResult Sync() => Execute(sync.SyncCommand, "Sync is not available here.", "A sync is running already.");
}
