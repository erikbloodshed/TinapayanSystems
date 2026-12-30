using AwesomeAssertions;
using TinapayanMMS.Components.Shared;
using TinapayanMMS.Components.Tests.Fixtures;
using TinapayanMMS.Presentation.Forms;

namespace TinapayanMMS.Components.Tests.Shared;

/// <summary>A form's status on its tint: every tone has a colour of its own, and only a fact that's a status is a badge.</summary>
public class StatusBadgeTests
{
    [Test]
    public async Task Every_tone_has_its_colour()
    {
        await using var context = AppServices.NewContext();
        var css = await File.ReadAllTextAsync(SheetRowTests.StyleSheet());

        foreach (var tone in Enum.GetValues<FormTone>())
        {
            var badge = context.Render<StatusBadge>(p => p.Add(b => b.Text, "Counting").Add(b => b.Tone, tone)).Find(".status-badge");

            badge.TextContent.Should().Be("Counting");
            css.Should().Contain($".{badge.ClassList.Single(c => c.StartsWith("tone-", StringComparison.Ordinal))} {{");
        }
    }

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
