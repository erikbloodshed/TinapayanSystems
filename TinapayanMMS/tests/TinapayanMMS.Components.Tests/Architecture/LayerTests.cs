using System.Reflection;
using System.Xml.Linq;
using AwesomeAssertions;

namespace TinapayanMMS.Components.Tests.Architecture;

/// <summary>
/// The layers (docs/adr/0010-layers-use-cases-and-drafts.md, ADR 0013): each project references only the layers it may,
/// the layers below the screens use no UI framework, and the app's side (Client, Presentation, Components) none of the
/// database's libraries. A reference the layers don't allow would be listed in StillThere, with what takes it away.
/// </summary>
public class LayerTests
{
    /// <summary>
    /// The projects each project under src and installer may reference (TinapayanMMS. left off). A project not here fails:
    /// a new project is a new place in the layers, decided in an ADR first. Components is the app's composition root and
    /// Server the server's: only the server sees Infrastructure and the use cases' implementations together (docs/adr/0002).
    /// The setup is apart from both (docs/adr/0031, 0034): MMS's own questions, plan and server over the business's one setup.
    /// </summary>
    private static readonly Dictionary<string, string[]> MayReference = new()
    {
        ["Domain"] = [],
        ["ApplicationCore"] = ["Domain", "Tinapayan.Shared.Core"],
        ["Infrastructure"] = ["Domain", "ApplicationCore", "Tinapayan.Shared.Postgres"],
        ["UseCases"] = ["ApplicationCore"],
        ["Server"] = ["Infrastructure", "UseCases"],
        ["Client"] = ["UseCases"],
        ["Presentation"] = ["ApplicationCore", "UseCases", "Tinapayan.Shared.Presentation"],
        ["Components"] = ["Presentation", "Client", "Tinapayan.Shared.Components"],
        ["Maui"] = ["Components", "Tinapayan.Shared.Windows"],
        ["Setup"] = ["Tinapayan.Shared.Setup.Terminal"],
    };

    /// <summary>The folders whose projects are in the layers: the app's and the server's, and the setup's.</summary>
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
                problems.Add($"{project} is not in the layers: decide its place in an ADR, then add it to MayReference");
                continue;
            }

            problems.AddRange(referenced
                .Where(target => !allowed.Contains(target) && !StillThere.ContainsKey($"{project} -> {target}"))
                .Select(target => $"{project} -> {target} is not allowed (docs/adr/0010)"));
        }

        problems.AddRange(StillThere.Keys
            .Where(edge => edge.Split(" -> ") is [var from, var to] && !(references.GetValueOrDefault(from)?.Contains(to) ?? false))
            .Select(edge => $"{edge} is gone: take it out of StillThere"));

        string.Join(Environment.NewLine, problems).Should().BeEmpty();
    }

    /// <summary>
    /// What each layer must not use, by assembly name: no UI framework below Components, none of the screens' Rx or
    /// DynamicData below Presentation, nothing of the database's on the app's side of the wire (docs/adr/0002), and no
    /// window under the setup's state and rules (docs/adr/0029).
    /// </summary>
    private static readonly (Assembly Layer, string[] Forbidden)[] Forbidden =
    [
        (Codebase.Domain, [.. UiFrameworks, .. ScreenLibraries, "Microsoft.EntityFrameworkCore"]),
        (Codebase.ApplicationCore, [.. UiFrameworks, .. ScreenLibraries]),
        (Codebase.Infrastructure, [.. UiFrameworks, .. ScreenLibraries]),
        (Codebase.UseCases, [.. UiFrameworks, .. ScreenLibraries, .. DatabaseLibraries]),
        (Codebase.Client, [.. UiFrameworks, .. ScreenLibraries, .. DatabaseLibraries]),
        (Codebase.Presentation, [.. UiFrameworks, .. DatabaseLibraries]),
        (Codebase.SharedPresentation, [.. UiFrameworks, .. DatabaseLibraries]),
        (Codebase.Components, DatabaseLibraries),
        (Codebase.SharedComponents, DatabaseLibraries),
        (Codebase.Setup, [.. UiFrameworks, .. WindowsDesktop, .. ScreenLibraries, .. DatabaseLibraries]),
    ];

    private static string[] DatabaseLibraries => ["TinapayanMMS.Infrastructure", "Microsoft.EntityFrameworkCore", "Npgsql", "Dapper"];

    private static string[] UiFrameworks => ["Microsoft.AspNetCore.Components", "Microsoft.JSInterop", "Microsoft.Maui", "Syncfusion", "Microsoft.WindowsAppSDK", "Microsoft.WinUI"];

    private static string[] ScreenLibraries => ["System.Reactive", "DynamicData"];

    private static string[] WindowsDesktop => ["PresentationFramework", "PresentationCore", "WindowsBase", "System.Xaml", "System.Windows.Forms", "WixToolset"];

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
        Path.GetFileNameWithoutExtension(projectFile).Replace("TinapayanMMS.", "", StringComparison.Ordinal);
}
