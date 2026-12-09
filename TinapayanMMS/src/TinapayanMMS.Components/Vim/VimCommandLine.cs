using TinapayanMMS.Presentation.Shared;

namespace TinapayanMMS.Components.Vim;

/// <summary>What a command typed after <c>:</c> asks for.</summary>
public enum VimCommandKind
{
    Save,
    New,
    Delete,
    Open,
    Revert,
    Screen,
    Settings,
    Print,
    Help,
}

/// <summary>A command read from the command line: what it asks for, the name typed after it, and the screen it shows.</summary>
public sealed record VimCommand(VimCommandKind Kind, string Text = "", AppScreen Screen = default);

/// <summary>
/// One command the command line knows: its name, how short it may be typed (as Vim's own, <c>:w</c> is
/// <c>:write</c>), and how the cheat sheet shows it.
/// </summary>
public sealed record VimCommandDefinition(string Name, int ShortestLength, VimCommandKind Kind, AppScreen Screen, bool TakesText, string Usage, string Description)
{
    /// <summary>Whether <paramref name="typed"/> names this command: its name, or the start of it at least as long as allowed.</summary>
    public bool IsNamedBy(string typed) =>
        typed.Length >= ShortestLength && typed.Length <= Name.Length && Name.StartsWith(typed, StringComparison.OrdinalIgnoreCase);
}

/// <summary>A command as <c>vim.js</c> reads it (<c>tinapayanVim.enable</c>, for its cheat sheet): how it's typed, and what it does.</summary>
public sealed record VimPageCommand(string Usage, string Description);

/// <summary>Reads what's typed after <c>:</c> into a command, or says why it can't.</summary>
public static class VimCommandLine
{
    /// <summary><see cref="Commands"/> as the page is handed them (VimKeys, and the page scripts' tests).</summary>
    public static IReadOnlyList<VimPageCommand> ForPage() => [.. Commands.Select(command => new VimPageCommand(command.Usage, command.Description))];

    public static IReadOnlyList<VimCommandDefinition> Commands { get; } =
    [
        new("write", 1, VimCommandKind.Save, default, false, ":w", "Save"),
        new("new", 3, VimCommandKind.New, default, false, ":new", "Start a new one"),
        new("delete", 3, VimCommandKind.Delete, default, false, ":delete", "Delete the one open, asking first"),
        new("edit", 1, VimCommandKind.Open, default, true, ":e name", "Open the one whose name matches, from the screen's list"),
        new("revert", 3, VimCommandKind.Revert, default, false, ":revert", "Throw away the changes since the last Save"),
        new("print", 3, VimCommandKind.Print, default, false, ":print", "Print the form open"),
        new("items", 2, VimCommandKind.Screen, AppScreen.Items, false, ":items", "Items"),
        new("suppliers", 3, VimCommandKind.Screen, AppScreen.Suppliers, false, ":suppliers", "Suppliers"),
        new("purchases", 2, VimCommandKind.Screen, AppScreen.PurchaseOrders, false, ":purchases", "Purchase Orders"),
        new("receiving", 3, VimCommandKind.Screen, AppScreen.Receiving, false, ":receiving", "Receiving"),
        new("requisitions", 3, VimCommandKind.Screen, AppScreen.Requisitions, false, ":requisitions", "Requisitions"),
        new("returns", 3, VimCommandKind.Screen, AppScreen.Returns, false, ":returns", "Returns"),
        new("stock", 3, VimCommandKind.Screen, AppScreen.StockControl, false, ":stock", "Stock Control"),
        new("reports", 3, VimCommandKind.Screen, AppScreen.Reports, false, ":reports", "Reports"),
        new("settings", 3, VimCommandKind.Settings, default, false, ":settings", "Settings"),
        new("help", 1, VimCommandKind.Help, default, false, ":help", "These keys"),
    ];

    /// <summary>
    /// The command <paramref name="line"/> asks for, or null with <paramref name="error"/> saying why: nothing typed, a
    /// name that's no command, or a command missing the name it needs (or given one it doesn't take).
    /// </summary>
    public static VimCommand? Parse(string line, out string error)
    {
        var text = line.Trim().TrimStart(':').TrimStart();
        var split = text.IndexOfAny([' ', '\t']);
        var name = split < 0 ? text : text[..split];
        var argument = split < 0 ? string.Empty : text[(split + 1)..].Trim();
        error = string.Empty;

        if (name.Length == 0)
        {
            error = "Type a command: :w saves, :e name opens one, :help lists them all.";
            return null;
        }

        if (Commands.FirstOrDefault(command => command.IsNamedBy(name)) is not { } definition)
        {
            error = $"Not a command: {name}. :help lists them all.";
            return null;
        }

        if (definition.TakesText && argument.Length == 0)
        {
            error = $"Say which one: {definition.Usage}";
            return null;
        }

        if (!definition.TakesText && argument.Length > 0)
        {
            error = $"{definition.Usage} takes nothing after it.";
            return null;
        }

        return new VimCommand(definition.Kind, argument, definition.Screen);
    }
}
