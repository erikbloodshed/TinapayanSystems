using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using TinapayanRMS.Components.Shared;
using TinapayanRMS.Components.Tests.Fixtures;
using TinapayanRMS.Presentation.Shared;

namespace TinapayanRMS.Components.Tests.Shared;

/// <summary>The Prompts dialog's box: a name shows what's typed, and a password, as Start Over asks one, hides it.</summary>
public class PromptHostTests
{
    [Test]
    [Arguments(false, "text")]
    [Arguments(true, "password")]
    public async Task A_password_prompt_hides_what_is_typed_and_a_name_prompt_shows_it(bool password, string type)
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();
        var host = context.Render<PromptHost>();
        var prompts = context.Services.GetRequiredService<Prompts>();

        var answer = prompts.AskAsync(new TextPromptRequest("Start Over", "Password", string.Empty, "And the app's password.", Password: password));

        await host.WaitForAssertionAsync(() => host.Find("#prompt-text").GetAttribute("type").Should().Be(type));
        prompts.Answer(null);
        (await answer).Should().BeNull();
    }
}
