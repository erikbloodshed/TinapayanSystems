using AwesomeAssertions;
using TinapayanMMS.Components.Shared;
using TinapayanMMS.Components.Tests.Fixtures;
using Tinapayan.Shared.Presentation.Screens;

namespace TinapayanMMS.Components.Tests.Shared;

/// <summary>A form's facts: only one that's a status is a badge.</summary>
public class FactTests
{
    [Test]
    public async Task Only_a_fact_with_a_tone_is_a_badge()
    {
        await using var context = AppServices.NewContext();

        var status = context.Render<Fact>(p => p.Add(f => f.Label, "Status").Add(f => f.Value, "Posted").Add(f => f.Tone, FormTone.Done));
        status.Find(".fact-value > .tone-done").TextContent.Should().Be("Posted");

        var number = context.Render<Fact>(p => p.Add(f => f.Label, "Count #").Add(f => f.Value, "CS-2026-0001"));
        number.FindAll(".status-badge").Should().BeEmpty();
        number.Find(".fact-value").TextContent.Trim().Should().Be("CS-2026-0001");
    }
}
