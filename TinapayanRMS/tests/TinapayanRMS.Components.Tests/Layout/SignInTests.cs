using AwesomeAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Presentation.App;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Testing.Components;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Components.Layout;
using TinapayanRMS.Components.Tests.Fixtures;
using TinapayanRMS.Presentation.App;

namespace TinapayanRMS.Components.Tests.Layout;

/// <summary>
/// The locked window (AppLock): the sign-in panel, which sets the first password or takes the password, and the layout,
/// which draws no screen until the first sign-in and keeps the screen it drew, out of reach, under the panel after that.
/// </summary>
public class SignInTests
{
    private static BunitContext NewContext(InMemoryAccessSettings settings, StubDatabaseUpdater? database = null, IServerAccount? server = null)
    {
        database ??= new StubDatabaseUpdater();
        var context = AppServices.NewContext();
        context.Services.AddSingleton<IAccessSettingsRepository>(settings);
        context.Services.AddSingleton<IDatabaseUpdater>(database);
        context.Services.AddSingleton(server ?? new StubServerAccount(database));
        return context.RenderingAsTheWebView();
    }

    private static async Task TypeAsync(IRenderedComponent<SignInScreen> panel, string id, string text, bool enter = false)
    {
        var box = panel.Find($"#{id}");
        await box.InputAsync(new ChangeEventArgs { Value = text });
        if (enter)
        {
            await panel.Find($"#{id}").KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });
        }
    }

    [Test]
    public async Task With_no_password_the_panel_asks_for_one_twice_and_setting_it_unlocks()
    {
        var settings = new InMemoryAccessSettings();
        await using var context = NewContext(settings);
        var appLock = context.Services.GetRequiredService<AppLock>();

        var panel = context.Render<SignInScreen>();
        await panel.WaitForAssertionAsync(() => panel.FindAll("input[type=password]").Should().HaveCount(2));

        await TypeAsync(panel, "sign-in-password", "pandesal 6am");
        await TypeAsync(panel, "sign-in-confirmation", "pandesal 6am", enter: true);

        await panel.WaitForAssertionAsync(() => appLock.IsLocked.Should().BeFalse());
        (await settings.VerifyAsync("pandesal 6am", CancellationToken.None)).Should().BeTrue();
    }

    [Test]
    public async Task A_wrong_password_says_so_in_the_panel_with_its_box_emptied_and_the_right_one_unlocks()
    {
        var settings = new InMemoryAccessSettings();
        await settings.CreatePasswordAsync("pandesal 6am", CancellationToken.None);
        await using var context = NewContext(settings);
        var appLock = context.Services.GetRequiredService<AppLock>();

        var panel = context.Render<SignInScreen>();
        await panel.WaitForAssertionAsync(() => panel.FindAll("input[type=password]").Should().ContainSingle());
        panel.FindAll(".caption").Should().BeEmpty("the box and its button say what to do");

        await TypeAsync(panel, "sign-in-password", "pandesal 7am", enter: true);
        await panel.WaitForAssertionAsync(() => panel.Find(".sign-in-error").TextContent.Should().Be("Incorrect password."));
        panel.Find("#sign-in-password").GetAttribute("value").Should().BeEmpty("the box is drawn afresh after a try");
        appLock.IsLocked.Should().BeTrue();

        await TypeAsync(panel, "sign-in-password", "pandesal 6am", enter: true);
        await panel.WaitForAssertionAsync(() => appLock.IsLocked.Should().BeFalse());
    }

    [Test]
    public async Task The_change_Enter_sends_while_the_password_is_checked_doesnt_come_back_in_the_fresh_box()
    {
        var settings = new InMemoryAccessSettings();
        await settings.CreatePasswordAsync("pandesal 6am", CancellationToken.None);
        await using var context = NewContext(settings);
        var signIn = context.Services.GetRequiredService<SignInState>();
        var panel = context.Render<SignInScreen>();
        await panel.WaitForAssertionAsync(() => panel.FindAll("input[type=password]").Should().ContainSingle());
        await panel.Find("#sign-in-password").InputAsync(new ChangeEventArgs { Value = "pandesal 7am" });

        // As the web view sends them: the key, then the box's text as a change, which lands while the check runs.
        settings.Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var enter = panel.Find("#sign-in-password").KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });
        await panel.Find("#sign-in-password").ChangeAsync(new ChangeEventArgs { Value = "pandesal 7am" });
        settings.Hold.SetResult();
        await enter;

        await panel.WaitForAssertionAsync(() => panel.Find(".sign-in-error").TextContent.Should().Be("Incorrect password."));
        signIn.Password.Should().BeEmpty();
        panel.Find("#sign-in-password").GetAttribute("value").Should().BeEmpty();
    }

    [Test]
    public async Task The_first_start_after_an_update_says_its_updating_the_data_then_asks_for_the_password()
    {
        var settings = new InMemoryAccessSettings();
        await settings.CreatePasswordAsync("pandesal 6am", CancellationToken.None);
        var database = new StubDatabaseUpdater { Updates = 1 };
        await using var context = NewContext(settings, database);

        var panel = context.Render<SignInScreen>();

        await panel.WaitForAssertionAsync(() => panel.Find(".caption").TextContent.Should().StartWith("Bringing the data up to this version"));
        panel.FindAll("input[type=password]").Should().BeEmpty("nothing is read from the database until it is ready");

        database.Release.SetResult();

        await panel.WaitForAssertionAsync(() => panel.FindAll("input[type=password]").Should().ContainSingle());
    }

    [Test]
    public async Task On_a_PC_whose_PostgreSQL_doesnt_let_the_app_in_the_panel_asks_for_postgress_password_and_setting_up_opens_it()
    {
        var database = new StubDatabaseUpdater { Unreachable = true };
        var server = new StubServerAccount(database) { Access = ServerAccess.NoAccount };
        await using var context = NewContext(new InMemoryAccessSettings(), database, server);

        var panel = context.Render<SignInScreen>();
        await panel.WaitForAssertionAsync(() => panel.Find(".caption").TextContent.Should().StartWith("TinapayanRMS cannot sign in to PostgreSQL on this computer yet."));
        panel.Find("label").TextContent.Should().Be("postgres's Password");

        await TypeAsync(panel, "sign-in-password", "postgres 17", enter: true);
        await panel.WaitForAssertionAsync(() => panel.Find(".sign-in-error").TextContent.Should().StartWith("That is not the password of PostgreSQL's postgres account."));
        panel.Find("#sign-in-password").GetAttribute("value").Should().BeEmpty("the box is drawn afresh after a try");

        await TypeAsync(panel, "sign-in-password", StubServerAccount.SuperuserPassword, enter: true);
        await panel.WaitForAssertionAsync(() => panel.FindAll("input[type=password]").Should().HaveCount(2, "the new database asks for the application's own password, twice"));
    }

    [Test]
    public async Task With_the_database_on_another_PC_the_panel_names_it_and_asks_for_the_apps_own_password_there()
    {
        var database = new StubDatabaseUpdater { Unreachable = true };
        await using var context = NewContext(new InMemoryAccessSettings(), database, new StubServerAccount(database) { Access = ServerAccess.NoAccount, OtherPc = "office-pc" });

        var panel = context.Render<SignInScreen>();

        await panel.WaitForAssertionAsync(() => panel.Find(".caption").TextContent.Should().StartWith("TinapayanRMS's database is on office-pc."));
        panel.Find("label").TextContent.Should().Be("tinapayanrms's Password");
    }

    [Test]
    public async Task Locked_after_a_sign_in_the_panel_asks_for_the_password_and_says_nothing_more()
    {
        var settings = new InMemoryAccessSettings();
        await settings.CreatePasswordAsync("pandesal 6am", CancellationToken.None);
        await using var context = NewContext(settings);
        var appLock = context.Services.GetRequiredService<AppLock>();
        appLock.Unlock();
        appLock.Lock();

        var panel = context.Render<SignInScreen>();

        await panel.WaitForAssertionAsync(() => panel.FindAll("input[type=password]").Should().ContainSingle());
        panel.FindAll(".caption").Should().BeEmpty();
    }

    [Test]
    public async Task Locking_the_window_closes_the_print_dialog_and_unlocking_it_doesnt()
    {
        var settings = new InMemoryAccessSettings();
        await settings.CreatePasswordAsync("pandesal 6am", CancellationToken.None);
        await using var context = NewContext(settings);
        var window = context.Services.GetRequiredService<FakeAppWindow>();
        var appLock = context.Services.GetRequiredService<AppLock>();
        appLock.Unlock();
        var layout = context.Render<MainLayout>();

        appLock.Lock();
        await layout.WaitForAssertionAsync(() => window.PrintDialogsClosed.Should().Be(1, "a dialog left up would show the printout over the sign-in panel"));

        appLock.Unlock();
        await layout.WaitForAssertionAsync(() => layout.FindAll("#sign-in-password").Should().BeEmpty());
        window.PrintDialogsClosed.Should().Be(1);
    }

    // A question's dialog is drawn over the whole window, the sign-in panel included: left open, anyone could click its Yes
    // without the password.
    [Test]
    public async Task Locking_the_window_answers_a_question_left_open_with_no()
    {
        await using var context = NewContext(new InMemoryAccessSettings());
        var appLock = context.Services.GetRequiredService<AppLock>();
        var confirmations = context.Services.GetRequiredService<Confirmations>();
        appLock.Unlock();
        var layout = context.Render<MainLayout>();
        var restore = confirmations.AskAsync("Restore this backup?");

        await context.Renderer.Dispatcher.InvokeAsync(appLock.Lock);

        await layout.WaitForAssertionAsync(() => confirmations.Question.Should().BeNull());
        (await restore).Should().BeFalse();
    }

    [Test]
    public async Task Locking_the_window_answers_a_question_about_unsaved_changes_with_cancel()
    {
        await using var context = NewContext(new InMemoryAccessSettings());
        var appLock = context.Services.GetRequiredService<AppLock>();
        var confirmations = context.Services.GetRequiredService<Confirmations>();
        appLock.Unlock();
        var layout = context.Render<MainLayout>();
        var save = confirmations.AskAboutUnsavedChangesAsync("Save changes to Pandesal?");

        await context.Renderer.Dispatcher.InvokeAsync(appLock.Lock);

        await layout.WaitForAssertionAsync(() => confirmations.Question.Should().BeNull());
        (await save).Should().Be(UnsavedChangesAnswer.Cancel, "neither saved nor discarded: the form stays as it was");
    }

    [Test]
    public async Task Locking_the_window_cancels_a_name_being_asked_for()
    {
        await using var context = NewContext(new InMemoryAccessSettings());
        var appLock = context.Services.GetRequiredService<AppLock>();
        var prompts = context.Services.GetRequiredService<Prompts>();
        appLock.Unlock();
        var layout = context.Render<MainLayout>();
        var name = prompts.AskAsync(new TextPromptRequest("Reset Database", "Password", string.Empty, "And the application's password.", Password: true));

        await context.Renderer.Dispatcher.InvokeAsync(appLock.Lock);

        await layout.WaitForAssertionAsync(() => prompts.Request.Should().BeNull());
        (await name).Should().BeNull();
    }

    // Closing a locked window asks about unsaved changes, over the panel: that question is the one asked for.
    [Test]
    public async Task A_question_asked_while_locked_waits_for_its_answer()
    {
        await using var context = NewContext(new InMemoryAccessSettings());
        var appLock = context.Services.GetRequiredService<AppLock>();
        var confirmations = context.Services.GetRequiredService<Confirmations>();
        appLock.Unlock();
        var layout = context.Render<MainLayout>();
        await context.Renderer.Dispatcher.InvokeAsync(appLock.Lock);
        await layout.WaitForAssertionAsync(() => layout.FindComponents<SignInScreen>().Should().ContainSingle());

        var save = confirmations.AskAboutUnsavedChangesAsync("Save changes to Pandesal?");

        await layout.WaitForAssertionAsync(() => layout.Find(".confirm-text").TextContent.Should().Be("Save changes to Pandesal?"));
        confirmations.Answer(UnsavedChangesAnswer.Save);
        (await save).Should().Be(UnsavedChangesAnswer.Save);
    }

    [Test]
    public async Task The_other_databases_pop_up_from_the_corners_button_and_one_opens_with_the_app_started_again()
    {
        await using var context = NewContext(new InMemoryAccessSettings());
        var databases = context.Services.GetRequiredService<InMemoryDatabases>();
        databases.Names.AddRange(["branch_2", "practice"]);
        var window = context.Services.GetRequiredService<FakeAppWindow>();

        var panel = context.Render<SignInScreen>();
        panel.Find(".sign-in-title + .sign-in-open-database").TextContent.Trim().Should().Be(databases.OpenName);
        await panel.WaitForAssertionAsync(() => panel.Find(".sign-in-page ~ .sign-in-databases .sign-in-database")
            .GetAttribute("aria-label").Should().Be("Databases"));
        panel.FindAll(".sign-in-databases button:not(.e-dropdown-btn)").Should().BeEmpty("the list is shown only once the button is pressed");

        // The list's buttons, drawn inside the dropdown's own button: the window's script moves its list into the page,
        // and bUnit's HTML parser, which can't nest a button in a button, puts them after it.
        panel.Find(".sign-in-databases .sign-in-database").Click();
        await panel.WaitForAssertionAsync(() => panel.FindAll(".sign-in-databases button:not(.e-dropdown-btn)").Select(b => b.TextContent.Trim())
            .Should().Equal("branch_2", "practice"));
        await panel.FindAll(".sign-in-databases button:not(.e-dropdown-btn)")[1].ClickAsync(new MouseEventArgs());

        await panel.WaitForAssertionAsync(() => window.Restarted.Should().Be(1));
        databases.Chosen.Should().Equal("practice");
    }

    [Test]
    public async Task With_one_database_the_panel_names_it_but_offers_no_other()
    {
        await using var context = NewContext(new InMemoryAccessSettings());

        var panel = context.Render<SignInScreen>();
        await panel.WaitForAssertionAsync(() => panel.FindAll("input[type=password]").Should().HaveCount(2));

        panel.Find(".sign-in-open-database").TextContent.Trim().Should().Be(context.Services.GetRequiredService<InMemoryDatabases>().OpenName);
        panel.FindAll(".sign-in-databases").Should().BeEmpty();
    }

    [Test]
    public async Task The_panel_left_is_let_go_though_its_state_and_the_lock_live_on()
    {
        var settings = new InMemoryAccessSettings();
        await using var context = NewContext(settings);

        // No wait on the panel: bUnit's would hold it. The database made ready first, so the panel's load
        // finds it ready, and the in-memory password reads at once.
        await context.Services.GetRequiredService<DatabaseReadiness>().EnsureReadyAsync();
        var left = context.ShowAndLeave<SignInScreen>(
            whileShown: panel => panel.FindAll("input[type=password]").Should().HaveCount(2));

        left.IsCollected().Should().BeTrue("the sign-in panel's state lives as long as the page, and must hold on to none of the panels drawn over it");
    }

    [Test]
    public async Task Before_the_first_sign_in_no_screen_is_built_and_the_title_bar_keeps_only_the_windows_buttons()
    {
        await using var context = NewContext(new InMemoryAccessSettings());
        var appLock = context.Services.GetRequiredService<AppLock>();

        var layout = context.Render<MainLayout>(parameters => parameters.Add(l => l.Body, Screen));

        layout.FindComponents<Probe>().Should().BeEmpty("nothing of the screens is drawn, or loaded, while the window is locked at first");
        layout.FindComponents<SignInScreen>().Should().ContainSingle();
        layout.FindAll(".app-titlebar button").Select(b => b.GetAttribute("aria-label")).Should().Equal("Minimize", "Maximize", "Close");

        await context.Renderer.Dispatcher.InvokeAsync(appLock.Unlock);

        await layout.WaitForAssertionAsync(() => layout.FindComponents<Probe>().Should().ContainSingle());
        layout.FindComponents<SignInScreen>().Should().BeEmpty();
        layout.Find(".app-screen").HasAttribute("inert").Should().BeFalse();
        layout.FindAll(".app-titlebar button").Select(b => b.GetAttribute("aria-label")).Should().Contain("Lock");
    }

    [Test]
    public async Task Locked_after_a_sign_in_the_screen_stays_as_it_was_out_of_reach_under_the_panel()
    {
        await using var context = NewContext(new InMemoryAccessSettings());
        var appLock = context.Services.GetRequiredService<AppLock>();
        appLock.Unlock();
        var layout = context.Render<MainLayout>(parameters => parameters.Add(l => l.Body, Screen));
        var screen = layout.FindComponent<Probe>().Instance;

        await layout.Find(".app-titlebar button[aria-label='Lock']").ClickAsync(new MouseEventArgs());

        await layout.WaitForAssertionAsync(() => layout.FindComponents<SignInScreen>().Should().ContainSingle());
        appLock.IsLocked.Should().BeTrue();
        layout.FindComponent<Probe>().Instance.Should().BeSameAs(screen, "the screen is not built again, so its unsaved edits stay");
        layout.Find(".app-screen").HasAttribute("inert").Should().BeTrue();
        layout.FindAll(".app-titlebar button").Select(b => b.GetAttribute("aria-label")).Should().Equal("Minimize", "Maximize", "Close");

        await context.Renderer.Dispatcher.InvokeAsync(appLock.Unlock);

        await layout.WaitForAssertionAsync(() => layout.FindComponents<SignInScreen>().Should().BeEmpty());
        layout.FindComponent<Probe>().Instance.Should().BeSameAs(screen);
        layout.Find(".app-screen").HasAttribute("inert").Should().BeFalse();
    }

    [Test]
    public async Task No_move_to_another_address_while_locked()
    {
        await using var context = NewContext(new InMemoryAccessSettings());
        var appLock = context.Services.GetRequiredService<AppLock>();
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        appLock.Unlock();
        context.Render<MainLayout>(parameters => parameters.Add(l => l.Body, Screen));

        await context.Renderer.Dispatcher.InvokeAsync(appLock.Lock);
        await context.Renderer.Dispatcher.InvokeAsync(() => navigation.NavigateTo("/products"));
        navigation.Uri.Should().NotEndWith("/products");

        await context.Renderer.Dispatcher.InvokeAsync(appLock.Unlock);
        await context.Renderer.Dispatcher.InvokeAsync(() => navigation.NavigateTo("/products"));
        navigation.Uri.Should().EndWith("/products");
    }

    private static readonly RenderFragment Screen = builder =>
    {
        builder.OpenComponent<Probe>(0);
        builder.CloseComponent();
    };

    /// <summary>A screen, standing in for the one at the address.</summary>
    private sealed class Probe : ComponentBase
    {
        protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddMarkupContent(0, "<p class=\"probe\">A screen</p>");
    }
}
