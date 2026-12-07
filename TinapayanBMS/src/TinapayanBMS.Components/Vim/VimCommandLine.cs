using TinapayanBMS.Presentation.Shared;

namespace TinapayanBMS.Components.Vim;

/// <summary>What a command typed after <c>:</c> asks for.</summary>
public enum VimCommandKind
{
    Save,
    New,
    Delete,
    Open,
    Screen,
    Settings,
    Print,
    Sync,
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
        new("orders", 2, VimCommandKind.Screen, AppScreen.Orders, false, ":orders", "Orders"),
        new("standing", 2, VimCommandKind.Screen, AppScreen.StandingOrders, false, ":standing", "Standing Orders"),
        new("prepare", 3, VimCommandKind.Screen, AppScreen.Prepare, false, ":prepare", "Prepare"),
        new("sheets", 2, VimCommandKind.Screen, AppScreen.BatchSheets, false, ":sheets", "Batch Sheets"),
        new("checks", 2, VimCommandKind.Screen, AppScreen.DailyChecks, false, ":checks", "Daily Checks"),
        new("stock", 3, VimCommandKind.Screen, AppScreen.Stock, false, ":stock", "Stock"),
        new("plan", 2, VimCommandKind.Screen, AppScreen.Plan, false, ":plan", "Plan"),
        new("packs", 2, VimCommandKind.Screen, AppScreen.Packs, false, ":packs", "Packs"),
        new("batches", 3, VimCommandKind.Screen, AppScreen.Batches, false, ":batches", "Batches"),
        new("mixes", 2, VimCommandKind.Screen, AppScreen.Mixes, false, ":mixes", "Mixes"),
        new("groups", 2, VimCommandKind.Screen, AppScreen.Groups, false, ":groups", "Groups"),
        new("products", 3, VimCommandKind.Screen, AppScreen.Products, false, ":products", "Products"),
        new("print", 3, VimCommandKind.Print, default, false, ":print", "Print what the screen has to print (Orders, Prepare, Plan)"),
        new("sync", 2, VimCommandKind.Sync, default, false, ":sync", "Sync from TinapayanRMS"),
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
