using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using TinapayanMMS.Components.Shared;

namespace TinapayanMMS.Components.Tests.Shared;

/// <summary>
/// A list card draws only the rows in view, working out which from the height of one: as the style sheet has it, or the
/// list would stop short of its last rows, or run on past them.
/// </summary>
public partial class SheetRowTests
{
    [Test]
    public void A_rows_height_is_the_style_sheets()
    {
        var css = File.ReadAllText(StyleSheet());

        LineRow().Match(css).Groups[1].Value.Should().Be(SheetRow.Height.ToString(CultureInfo.InvariantCulture));
        css.Should().Contain("--sheet-row: var(--line-row);").And.Contain("--sheet-line: var(--grid-line);");
    }

    internal static string StyleSheet([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "../../../src/TinapayanMMS.Components/wwwroot/app.css"));

    [GeneratedRegex(@"--line-row: ([\d.]+)px;")]
    private static partial Regex LineRow();
}
