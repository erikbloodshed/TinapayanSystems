using System.Text.RegularExpressions;
using AwesomeAssertions;

namespace Tinapayan.Shared.Components.Tests.Controls;

/// <summary>
/// The tables are drawn from the variables the cards are, and keep the colours they had before the cards turned white
/// (docs/adr/0019): one rule sets them again on every kind of table.
/// </summary>
public partial class DatagridLookTests
{
    [Test]
    [Arguments(".line-grid")]
    [Arguments(".table-card-lines")]
    [Arguments(".list-card .sheet-scroll")]
    [Arguments(".e-ddl.e-popup.pick-table")]
    public void A_table_keeps_its_colours(string table)
    {
        var css = File.ReadAllText(ReportTableTests.StyleSheet());
        var rule = TablesRule().Match(css);

        rule.Groups["tables"].Value.Split(',', StringSplitOptions.TrimEntries).Should().Contain(table);
        rule.Groups["colours"].Value.Should()
            .Contain("--page-background: #e6e9ef;").And.Contain("--card-background: #eff1f5;").And.Contain("--card-border: var(--grid-line);")
            .And.Contain("--hover-background: var(--grid-line);").And.Contain("--row-hover: #e6e9ef;");
        css.Should().Contain("--grid-line: #dce0e8;");
    }

    [GeneratedRegex(@"\*/\s*(?<tables>[^{}/]+)\{(?<colours>[^}]*--card-background: #eff1f5;[^}]*)\}")]
    private static partial Regex TablesRule();
}
