using AwesomeAssertions;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Tests.Fixtures;
using Tinapayan.Shared.Presentation.Screens;

namespace Tinapayan.Shared.Components.Tests.Controls;

/// <summary>An order's status on its tint: every tone has a colour of its own.</summary>
public class StatusBadgeTests
{
    [Test]
    public async Task Every_tone_has_its_colour()
    {
        await using var context = AppServices.NewContext();
        var css = await File.ReadAllTextAsync(ReportTableTests.StyleSheet());

        foreach (var tone in Enum.GetValues<FormTone>())
        {
            var badge = context.Render<StatusBadge>(p => p.Add(b => b.Text, "Counting").Add(b => b.Tone, tone)).Find(".status-badge");

            badge.TextContent.Should().Be("Counting");
            css.Should().Contain($".{badge.ClassList.Single(c => c.StartsWith("tone-", StringComparison.Ordinal))} {{");
        }
    }
}
