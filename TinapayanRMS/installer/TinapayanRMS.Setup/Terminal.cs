using System.Globalization;
using System.Text;
using Spectre.Console;
using TinapayanRMS.Setup.Core.Windows;

namespace TinapayanRMS.Setup;

/// <summary>
/// What setup says, as a Linux package manager says it (docs/adr/0023): "::" for each part, a line for each step, "==>" for
/// how it ended, in the app's Sapphire where the terminal has colour. Every line goes to the run's log too
/// (%ProgramData%\TinapayanRMS\Setup\Logs), with the time; a password is never written to either.
/// </summary>
internal static class Terminal
{
    // Catppuccin Latte's Sapphire, the app's accent (Components/wwwroot/app.css).
    private static readonly Color Sapphire = new(32, 159, 181);
    private static StreamWriter? log;

    public static string? LogFile { get; private set; }

    public static void OpenLog(string folder)
    {
        Folders.Protect(folder);
        LogFile = Path.Combine(folder, $"setup-{DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}.log");
        log = new StreamWriter(LogFile, append: true, new UTF8Encoding(false)) { AutoFlush = true };
    }

    public static void CloseLog() => log?.Dispose();

    public static void Log(string text) => log?.WriteLine($"{DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture)} {text}");

    public static void Title(string text)
    {
        AnsiConsole.Write(new Markup($"[bold {Sapphire.ToMarkup()}]{Markup.Escape(text)}[/]\n\n"));
        Log(text);
    }

    /// <summary>A part of the run: ":: Installing".</summary>
    public static void Part(string text)
    {
        AnsiConsole.Write(new Markup($"\n[bold {Sapphire.ToMarkup()}]::[/] [bold]{Markup.Escape(text)}[/]\n"));
        Log($":: {text}");
    }

    /// <summary>A line under a part, with what's said of it at the end of the line, dotted to it.</summary>
    public static void Line(string text, string? said = null, bool problem = false)
    {
        var width = Math.Max(60, Math.Min(Console.IsOutputRedirected ? 100 : Console.WindowWidth - 4, 100));
        var dots = said is null ? "" : " " + new string('.', Math.Max(3, width - text.Length - said.Length - 5)) + " ";
        var colour = problem ? "red" : "green";
        AnsiConsole.Write(new Markup($"   {Markup.Escape(text)}[grey]{Markup.Escape(dots)}[/]{(said is null ? "" : $"[{colour}]{Markup.Escape(said)}[/]")}\n"));
        Log($"   {text}{dots}{said}");
    }

    public static void Note(string text)
    {
        AnsiConsole.Write(new Markup($"   [grey]{Markup.Escape(text)}[/]\n"));
        Log($"   {text}");
    }

    public static void Problem(string text)
    {
        AnsiConsole.Write(new Markup($"   [red]{Markup.Escape(text)}[/]\n"));
        Log($"   ! {text}");
    }

    /// <summary>How it ended: "==> Done."</summary>
    public static void End(string text, bool failed = false)
    {
        AnsiConsole.Write(new Markup($"\n[bold {(failed ? "red" : Sapphire.ToMarkup())}]==>[/] [bold]{Markup.Escape(text)}[/]\n"));
        Log($"==> {text}");
    }

    /// <summary>Something shown on the screen and kept out of the log: the postgres password setup made.</summary>
    public static void Secret(string label, string secret)
    {
        AnsiConsole.Write(new Markup($"   {Markup.Escape(label)} [bold]{Markup.Escape(secret)}[/]\n"));
        Log($"   {label} (shown on the screen, kept out of this log)");
    }

    public static string Megabytes(long bytes) => string.Format(CultureInfo.InvariantCulture, "{0:0.0} MB", bytes / (1024.0 * 1024.0));
}
