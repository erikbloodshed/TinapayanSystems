using System.Reflection;
using System.Xml.Linq;
using AwesomeAssertions;

namespace TinapayanSMS.Components.Tests.Architecture;

/// <summary>
/// The layers (PLAN.md, "Solution structure"): each project references only the layers it may, and the layers below the
/// screens use no UI framework. A reference the layers don't allow is listed in StillThere, with what takes it away; one
/// that's gone must go from the list too, so the list only shrinks. As TinapayanRMS's, without its UseCases and Pricing,
/// and with one server, the Sales Order API, as its Recipe API is.
/// </summary>
public class LayerTests
{
    /// <summary>
    /// The projects each project under src and installer may reference (TinapayanSMS. left off). A project not here fails: a new project
    /// is a new place in the layers, decided in PLAN.md first. Components is the composition root (ServiceRegistration), the
    /// one place above Infrastructure that sees it, with Maui, the app, above that.
    /// </summary>
    private static readonly Dictionary<string, string[]> MayReference = new()
    {
        ["Domain"] = [],
        ["ApplicationCore"] = ["Domain", "Tinapayan.Shared.Core"],
        ["Infrastructure"] = ["Domain", "ApplicationCore", "Tinapayan.Shared.Postgres"],
        ["Presentation"] = ["Domain", "ApplicationCore", "Tinapayan.Shared.Presentation"],
        ["Components"] = ["Presentation", "Infrastructure", "Tinapayan.Shared.Components"],
        ["Maui"] = ["Components", "Tinapayan.Shared.Windows"],
        // The read-only LAN API TinapayanBMS pulls sales orders from: on the database, with nothing of the screens.
        ["SalesOrderApi"] = ["Infrastructure"],
        // Apart from all of them (the repository's docs/adr/0003): it hands what this app is to the one setup the business's apps
        // share, which reaches the app only by running it.
        ["Setup"] = ["Tinapayan.Shared.Setup.Terminal"],
    };

    /// <summary>The folders whose projects are in the layers: the app's and its servers', and the setup's.</summary>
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
                problems.Add($"{project} is not in the layers: decide its place in PLAN.md, then add it to MayReference");
                continue;
            }

            problems.AddRange(referenced
                .Where(target => !allowed.Contains(target) && !StillThere.ContainsKey($"{project} -> {target}"))
                .Select(target => $"{project} -> {target} is not allowed (PLAN.md, Solution structure)"));
        }

        problems.AddRange(StillThere.Keys
            .Where(edge => edge.Split(" -> ") is [var from, var to] && !(references.GetValueOrDefault(from)?.Contains(to) ?? false))
            .Select(edge => $"{edge} is gone: take it out of StillThere"));

        string.Join(Environment.NewLine, problems).Should().BeEmpty();
    }

    /// <summary>
    /// What each layer below the screens must not use, by assembly name: no UI framework below Components, and none of the
    /// screens' Rx or DynamicData below Presentation.
    /// </summary>
    private static readonly (Assembly Layer, string[] Forbidden)[] Forbidden =
    [
        (Codebase.Domain, [.. UiFrameworks, .. ScreenLibraries, "Microsoft.EntityFrameworkCore"]),
        (Codebase.ApplicationCore, [.. UiFrameworks, .. ScreenLibraries]),
        (Codebase.Infrastructure, [.. UiFrameworks, .. ScreenLibraries]),
        (Codebase.Presentation, UiFrameworks),
        (Codebase.SharedPresentation, UiFrameworks),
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
        Path.GetFileNameWithoutExtension(projectFile).Replace("TinapayanSMS.", "", StringComparison.Ordinal);
}
