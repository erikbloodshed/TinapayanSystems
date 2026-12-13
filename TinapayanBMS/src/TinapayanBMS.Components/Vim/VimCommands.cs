using Tinapayan.Shared.Components.Vim;
using TinapayanBMS.Presentation.Shared;

namespace TinapayanBMS.Components.Vim;

/// <summary>What the app's command line knows: its screens by name, and what they can do.</summary>
public static class VimCommands
{
    public static VimCommandLine Line { get; } = new(
    [
        new("write", 1, VimCommandKind.Save, null, false, ":w", "Save"),
        new("new", 3, VimCommandKind.New, null, false, ":new", "Start a new one"),
        new("delete", 3, VimCommandKind.Delete, null, false, ":delete", "Delete the one open, asking first"),
        new("edit", 1, VimCommandKind.Open, null, true, ":e name", "Open the one whose name matches, from the screen's list"),
        new("orders", 2, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.Orders), false, ":orders", "Orders"),
        new("standing", 2, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.StandingOrders), false, ":standing", "Standing Orders"),
        new("prepare", 3, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.Prepare), false, ":prepare", "Prepare"),
        new("sheets", 2, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.BatchSheets), false, ":sheets", "Batch Sheets"),
        new("checks", 2, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.DailyChecks), false, ":checks", "Daily Checks"),
        new("stock", 3, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.Stock), false, ":stock", "Stock"),
        new("plan", 2, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.Plan), false, ":plan", "Plan"),
        new("packs", 2, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.Packs), false, ":packs", "Packs"),
        new("batches", 3, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.Batches), false, ":batches", "Batches"),
        new("mixes", 2, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.Mixes), false, ":mixes", "Mixes"),
        new("groups", 2, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.Groups), false, ":groups", "Groups"),
        new("products", 3, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.Products), false, ":products", "Products"),
        new("print", 3, VimCommandKind.Print, null, false, ":print", "Print what the screen has to print (Orders, Prepare, Plan)"),
        new("sync", 2, VimCommandKind.Sync, null, false, ":sync", "Sync from TinapayanRMS"),
        new("settings", 3, VimCommandKind.Settings, null, false, ":settings", "Settings"),
        new("help", 1, VimCommandKind.Help, null, false, ":help", "These keys"),
    ]);
}
