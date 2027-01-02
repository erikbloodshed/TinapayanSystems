using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Tests.Fixtures;
using Tinapayan.Shared.Presentation.Screens;

namespace Tinapayan.Shared.Components.Tests.Controls;

/// <summary>The Prompts dialog's box: a name shows what's typed, and a password, as Reset Database asks one, hides it; and a password's change.</summary>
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

        var answer = prompts.AskAsync(new TextPromptRequest("Reset Database", "Password", string.Empty, "And the application's password.", Password: password));

        await host.WaitForAssertionAsync(() => host.Find("#prompt-text").GetAttribute("type").Should().Be(type));
        prompts.Answer(null);
        (await answer).Should().BeNull();
    }

    [Test]
    public async Task A_password_refused_keeps_the_dialog_with_its_boxes_empty_and_one_changed_closes_it()
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();
        var host = context.Render<PromptHost>();
        var prompts = context.Services.GetRequiredService<Prompts>();
        List<PasswordsTyped> tries = [];

        var done = prompts.ChangePasswordAsync(new PasswordPromptRequest("Change Password", AsksCurrent: true, 8, typed =>
        {
            tries.Add(typed);
            return Task.FromResult(typed.Current == "pandesal 6am");
        }));

        await TryAsync("pandesal 7am");
        await host.WaitForAssertionAsync(() => Boxes().Should().Equal("", "", ""));
        done.IsCompleted.Should().BeFalse();

        await TryAsync("pandesal 6am");
        await done.WaitAsync(TimeSpan.FromSeconds(10));
        prompts.Request.Should().BeNull();
        tries.Should().Equal(new PasswordsTyped("pandesal 7am", "ensaymada", "ensaymada"), new PasswordsTyped("pandesal 6am", "ensaymada", "ensaymada"));

        string[] Boxes() => [.. host.FindAll("input").Select(box => box.GetAttribute("value") ?? "")];

        async Task TryAsync(string current)
        {
            await host.WaitForAssertionAsync(() => host.FindAll("input[type=password]").Count.Should().Be(3));
            await host.Find("#current-password").InputAsync(current);
            await host.Find("#new-password").InputAsync("ensaymada");
            await host.Find("#password-confirmation").InputAsync("ensaymada");
            await host.FindAll("button").Single(b => b.TextContent.Trim() == "OK").ClickAsync(new());
        }
    }

    [Test]
    public async Task With_a_box_empty_OK_tries_nothing_and_goes_to_it()
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();
        var host = context.Render<PromptHost>();
        var prompts = context.Services.GetRequiredService<Prompts>();
        _ = prompts.ChangePasswordAsync(new PasswordPromptRequest("Change Password", AsksCurrent: true, 8,
            _ => throw new InvalidOperationException("Nothing was to be changed.")));
        await host.WaitForAssertionAsync(() => host.Find("#current-password").Should().NotBeNull());

        await host.Find("#current-password").InputAsync("pandesal 6am");
        await host.FindAll("button").Single(b => b.TextContent.Trim() == "OK").ClickAsync(new());

        context.JSInterop.Invocations["tinapayan.focus"][^1].Arguments[0].Should().Be("new-password");
        host.Find("#current-password").GetAttribute("value").Should().Be("pandesal 6am");
    }

    [Test]
    public async Task One_cancelled_while_it_runs_leaves_what_is_asked_next_alone()
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();
        var host = context.Render<PromptHost>();
        var prompts = context.Services.GetRequiredService<Prompts>();
        var refused = new TaskCompletionSource<bool>();
        _ = prompts.ChangePasswordAsync(new PasswordPromptRequest("Set Password", AsksCurrent: false, 8, _ => refused.Task));
        await host.WaitForAssertionAsync(() => host.Find("#new-password").Should().NotBeNull());
        await host.Find("#new-password").InputAsync("ensaymada");
        await host.Find("#password-confirmation").InputAsync("ensaymada");
        var trying = host.FindAll("button").Single(b => b.TextContent.Trim() == "OK").ClickAsync(new());

        prompts.Answer(null);
        var name = prompts.AskAsync(new TextPromptRequest("New Category", "Name", string.Empty));
        await host.WaitForAssertionAsync(() => host.Find("#prompt-text").Should().NotBeNull());
        await host.Find("#prompt-text").InputAsync("Breads");
        refused.SetResult(true);
        await trying;

        prompts.Request!.Title.Should().Be("New Category");
        await host.FindAll("button").Single(b => b.TextContent.Trim() == "OK").ClickAsync(new());
        (await name).Should().Be("Breads");
    }

    [Test]
    public async Task With_no_password_yet_the_current_one_isnt_asked_for_and_Cancel_changes_nothing()
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();
        var host = context.Render<PromptHost>();
        var prompts = context.Services.GetRequiredService<Prompts>();

        var done = prompts.ChangePasswordAsync(new PasswordPromptRequest("Set Password", AsksCurrent: false, 8,
            _ => throw new InvalidOperationException("Nothing was to be changed.")));

        await host.WaitForAssertionAsync(() => host.Find("#new-password").Should().NotBeNull());
        host.FindAll("#current-password").Should().BeEmpty();
        await host.FindAll("button").Single(b => b.TextContent.Trim() == "Cancel").ClickAsync(new());

        await done.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Test]
    public async Task A_choice_prompt_with_a_number_shows_its_box_at_the_starting_figure_and_OK_answers_the_number_typed()
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();
        var host = context.Render<PromptHost>();
        var prompts = context.Services.GetRequiredService<Prompts>();

        var answer = prompts.AskChoiceAsync(new ChoicePromptRequest(
            "Make In-House Ingredient", "Name", "Custard", "Category", ["In-House"], 0, null, new ChoicePromptNumber("Weight Loss %", 3m, 0m, 99.99m)));

        await host.WaitForAssertionAsync(() => host.Find("#prompt-number").GetAttribute("value").Should().Be("3.00"));
        await host.Find("#prompt-number").InputAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "7.5" });
        await host.FindAll("button").Single(b => b.TextContent.Trim() == "OK").ClickAsync(new());

        (await answer).Should().Be(new ChoicePromptResult("Custard", 0, 7.5m));
    }

    [Test]
    public async Task A_choice_prompt_without_a_number_has_no_number_box_and_answers_none()
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();
        var host = context.Render<PromptHost>();
        var prompts = context.Services.GetRequiredService<Prompts>();

        var answer = prompts.AskChoiceAsync(new ChoicePromptRequest("Move to In-House", "Name", "Custard", "Category", ["In-House"], 0));

        await host.WaitForAssertionAsync(() => host.Find("#prompt-text").Should().NotBeNull());
        host.FindAll("#prompt-number").Should().BeEmpty();
        await host.FindAll("button").Single(b => b.TextContent.Trim() == "OK").ClickAsync(new());

        (await answer).Should().Be(new ChoicePromptResult("Custard", 0));
    }
}
