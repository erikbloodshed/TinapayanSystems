using System.Reflection;
using System.Xml.Linq;
using AwesomeAssertions;

namespace TinapayanRMS.Components.Tests.Architecture;

/// <summary>
/// The layers (docs/adr/0002-layers-use-cases-and-drafts.md): each project references only the layers it may, and the
/// layers below the screens use no UI framework. A reference the layers don't allow that was there on 2026-11-20 is
/// listed, with what takes it away; one that's gone must go from the list too, so the list only shrinks.
/// </summary>
public class LayerTests
{
    /// <summary>
    /// The projects each project under src and installer may reference (TinapayanRMS. left off). A project not here fails:
    /// a new project is a new place in the layers, decided in an ADR first. Components is the composition root
    /// (ServiceRegistration), the one place above Infrastructure that sees it, with Maui, the app, above that. The setup is
    /// apart from all of them (docs/adr/0023): its rules and transaction, Setup.Core, reach the app only by running it, and
    /// its terminal program, Setup, reaches them alone.
    /// </summary>
    private static readonly Dictionary<string, string[]> MayReference = new()
    {
        ["Domain"] = [],
        ["ApplicationCore"] = ["Domain", "Tinapayan.Shared.Core"],
        ["Pricing"] = ["ApplicationCore"],
        ["Infrastructure"] = ["Domain", "ApplicationCore", "Tinapayan.Shared.Postgres"],
        ["UseCases"] = ["ApplicationCore", "Pricing"],
        ["Presentation"] = ["Domain", "ApplicationCore", "Pricing", "UseCases"],
        ["Components"] = ["Presentation", "Infrastructure"],
        ["Maui"] = ["Components"],
        ["Mcp"] = ["Infrastructure", "Pricing"],
        ["RecipeApi"] = ["Infrastructure", "Pricing"],
        ["Setup.Core"] = [],
        ["Setup"] = ["Setup.Core"],
    };

    /// <summary>The folders whose projects are in the layers: the app's and the servers', and the setup's.</summary>
    private static readonly string[] ProjectFolders = ["src", "installer"];

    /// <summary>References the layers don't allow that are still there, each with what takes it away.</summary>
    private static readonly Dictionary<string, string> StillThere = new()
    {
    };

    [Test]
    public void Each_project_references_only_the_layers_it_may()
    {
        var references = ProjectFolders
            .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(Codebase.RepositoryRoot(), folder), "*.csproj", SearchOption.AllDirectories))
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToDictionary(ShortName, file => XDocument.Load(file).Descendants("ProjectReference")
                .Select(reference => ShortName(reference.Attribute("Include")!.Value.Replace('\\', Path.DirectorySeparatorChar)))
                .ToList());

        var problems = new List<string>();
        foreach (var (project, referenced) in references.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            if (!MayReference.TryGetValue(project, out var allowed))
            {
                problems.Add($"{project} isn't in the layers: decide its place in an ADR, then add it to MayReference");
                continue;
            }

            problems.AddRange(referenced
                .Where(target => !allowed.Contains(target) && !StillThere.ContainsKey($"{project} -> {target}"))
                .Select(target => $"{project} -> {target} isn't allowed (docs/adr/0002)"));
        }

        problems.AddRange(StillThere.Keys
            .Where(edge => edge.Split(" -> ") is [var from, var to] && !(references.GetValueOrDefault(from)?.Contains(to) ?? false))
            .Select(edge => $"{edge} is gone: take it out of StillThere"));

        string.Join(Environment.NewLine, problems).Should().BeEmpty();
    }

    /// <summary>
    /// What each layer below the screens must not use, by assembly name: no UI framework below Components, and none of the
    /// screens' Rx or DynamicData below Presentation, so the Recipe API and the MCP server stay plain net11.0. Setup's rules
    /// use none of them, nor the app's database code, nor a console UI (docs/adr/0023): its terminal program draws them.
    /// </summary>
    private static readonly (Assembly Layer, string[] Forbidden)[] Forbidden =
    [
        (Codebase.Domain, [.. UiFrameworks, .. ScreenLibraries, "Microsoft.EntityFrameworkCore"]),
        (Codebase.ApplicationCore, [.. UiFrameworks, .. ScreenLibraries]),
        (Codebase.Pricing, [.. UiFrameworks, .. ScreenLibraries]),
        (Codebase.Infrastructure, [.. UiFrameworks, .. ScreenLibraries]),
        (Codebase.UseCases, [.. UiFrameworks, .. ScreenLibraries, "Microsoft.EntityFrameworkCore"]),
        (Codebase.Presentation, UiFrameworks),
        (Codebase.SetupCore, [.. UiFrameworks, .. ScreenLibraries, "TinapayanRMS.", "Microsoft.EntityFrameworkCore", "Npgsql", "Spectre.Console", "WixToolset"]),
    ];

    private static string[] UiFrameworks => ["Microsoft.AspNetCore.Components", "Microsoft.JSInterop", "Microsoft.Maui", "Syncfusion", "Microsoft.WindowsAppSDK", "Microsoft.WinUI"];

    private static string[] ScreenLibraries => ["System.Reactive", "DynamicData"];

    [Test]
    public void The_layers_below_the_screens_use_no_UI_framework()
    {
        var problems = Forbidden
            .SelectMany(rule => rule.Layer.GetReferencedAssemblies()
                .Where(used => rule.Forbidden.Any(prefix => used.Name!.StartsWith(prefix, StringComparison.Ordinal)))
                .Select(used => $"{rule.Layer.GetName().Name} uses {used.Name}"))
            .ToList();

        string.Join(Environment.NewLine, problems).Should().BeEmpty();
    }

    private static string ShortName(string projectFile) =>
        Path.GetFileNameWithoutExtension(projectFile).Replace("TinapayanRMS.", "", StringComparison.Ordinal);
}
