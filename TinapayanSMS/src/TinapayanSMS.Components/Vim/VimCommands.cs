using Tinapayan.Shared.Components.Vim;
using TinapayanSMS.Presentation.Shared;

namespace TinapayanSMS.Components.Vim;

/// <summary>What the app's command line knows: its screens by name, and what they can do.</summary>
public static class VimCommands
{
    public static VimCommandLine Line { get; } = new(
    [
        new("write", 1, VimCommandKind.Save, null, false, ":w", "Save"),
        new("new", 3, VimCommandKind.New, null, false, ":new", "Start a new one"),
        new("delete", 3, VimCommandKind.Delete, null, false, ":delete", "Delete the one open, asking first"),
        new("edit", 1, VimCommandKind.Open, null, true, ":e name", "Open the one whose name matches, from the screen's list"),
        new("orders", 2, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.SalesOrders), false, ":orders", "Sales Orders"),
        new("customers", 2, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.Customers), false, ":customers", "Customers"),
        new("products", 3, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.Products), false, ":products", "Products"),
        new("reports", 3, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.Reports), false, ":reports", "Reports"),
        new("print", 3, VimCommandKind.Print, null, false, ":print", "Print what the screen has to print"),
        new("settings", 3, VimCommandKind.Settings, null, false, ":settings", "Settings"),
        new("help", 1, VimCommandKind.Help, null, false, ":help", "These keys"),
    ]);
}
