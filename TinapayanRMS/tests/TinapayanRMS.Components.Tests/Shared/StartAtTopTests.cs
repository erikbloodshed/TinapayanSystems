using AwesomeAssertions;
using TinapayanRMS.Components.Shared;
using TinapayanRMS.Components.Tests.Fixtures;

namespace TinapayanRMS.Components.Tests.Shared;

/// <summary>A form's tables go back to their first line as another record takes the form's place, and stay put while one is typed into.</summary>
public class StartAtTopTests
{
    private static readonly string[] Panes = ["brand-prices", "price-history"];

    [Test]
    public async Task The_tables_start_at_the_top_for_another_record_only()
    {
        await using var context = AppServices.NewContext();

        var start = context.Render<StartAtTop>(parameters => parameters.Add(p => p.Record, 3).Add(p => p.Panes, Panes));
        Scrolls().Should().ContainSingle().Which.Should().Equal("brand-prices", "price-history");

        start.Render(parameters => parameters.Add(p => p.Record, 3).Add(p => p.Panes, Panes));
        Scrolls().Should().ContainSingle("it is the same record, drawn again");

        start.Render(parameters => parameters.Add(p => p.Record, 4).Add(p => p.Panes, Panes));
        Scrolls().Should().HaveCount(2);

        List<object?[]> Scrolls() => [.. context.JSInterop.Invocations["tinapayan.scrollToTop"].Select(i => i.Arguments.ToArray())];
    }
}
