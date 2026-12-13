using Tinapayan.Shared.Components.Vim;
using TinapayanRMS.Presentation.Shared;

namespace TinapayanRMS.Components.Vim;

/// <summary>What the app's command line knows: its screens by name, and what they can do.</summary>
public static class VimCommands
{
    public static VimCommandLine Line { get; } = new(
    [
        new("write", 1, VimCommandKind.Save, null, false, ":w", "Save"),
        new("new", 3, VimCommandKind.New, null, false, ":new", "Start a new one"),
        new("delete", 3, VimCommandKind.Delete, null, false, ":delete", "Delete the one open, asking first"),
        new("edit", 1, VimCommandKind.Open, null, true, ":e name", "Open the one whose name matches, from the screen's list"),
        new("revert", 3, VimCommandKind.Revert, null, false, ":revert", "Throw away the changes since the last Save (Products)"),
        new("raw", 2, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.RawMaterials), false, ":raw", "Raw Materials"),
        new("sub", 3, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.SubRecipes), false, ":sub", "Sub-Recipes"),
        new("products", 3, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.Products), false, ":products", "Products"),
        new("reports", 3, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.Reports), false, ":reports", "Reports"),
        new("simulator", 2, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.PriceSimulator), false, ":simulator", "Price Simulator"),
        new("print", 3, VimCommandKind.Print, null, false, ":print", "Print what Products has open"),
        new("settings", 3, VimCommandKind.Settings, null, false, ":settings", "Settings"),
        new("help", 1, VimCommandKind.Help, null, false, ":help", "These keys"),
    ]);
}
