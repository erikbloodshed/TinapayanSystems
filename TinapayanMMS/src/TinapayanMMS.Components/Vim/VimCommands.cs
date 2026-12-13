using Tinapayan.Shared.Components.Vim;
using TinapayanMMS.Presentation.Shared;

namespace TinapayanMMS.Components.Vim;

/// <summary>What the app's command line knows: its screens by name, and what they can do.</summary>
public static class VimCommands
{
    public static VimCommandLine Line { get; } = new(
    [
        new("write", 1, VimCommandKind.Save, null, false, ":w", "Save"),
        new("new", 3, VimCommandKind.New, null, false, ":new", "Start a new one"),
        new("delete", 3, VimCommandKind.Delete, null, false, ":delete", "Delete the one open, asking first"),
        new("edit", 1, VimCommandKind.Open, null, true, ":e name", "Open the one whose name matches, from the screen's list"),
        new("revert", 3, VimCommandKind.Revert, null, false, ":revert", "Throw away the changes since the last Save"),
        new("print", 3, VimCommandKind.Print, null, false, ":print", "Print the form open"),
        new("items", 2, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.Items), false, ":items", "Items"),
        new("suppliers", 3, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.Suppliers), false, ":suppliers", "Suppliers"),
        new("purchases", 2, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.PurchaseOrders), false, ":purchases", "Purchase Orders"),
        new("receiving", 3, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.Receiving), false, ":receiving", "Receiving"),
        new("requisitions", 3, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.Requisitions), false, ":requisitions", "Requisitions"),
        new("returns", 3, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.Returns), false, ":returns", "Returns"),
        new("stock", 3, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.StockControl), false, ":stock", "Stock Control"),
        new("reports", 3, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.Reports), false, ":reports", "Reports"),
        new("settings", 3, VimCommandKind.Settings, null, false, ":settings", "Settings"),
        new("help", 1, VimCommandKind.Help, null, false, ":help", "These keys"),
    ]);
}
