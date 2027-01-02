using AwesomeAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Presentation.App;
using Tinapayan.Shared.Testing.Components;
using TinapayanSMS.ApplicationCore.Interfaces;
using TinapayanSMS.Components.Layout;
using TinapayanSMS.Components.Tests.Fixtures;
using TinapayanSMS.Presentation.App;

namespace TinapayanSMS.Components.Tests.Layout;

/// <summary>
/// The locked window (AppLock): the sign-in panel, which sets the first password or takes the password, and the layout,
/// which draws no screen until the first sign-in and keeps the screen it drew, out of reach, under the panel after that.
/// </summary>
public class SignInTests
{
    private static BunitContext NewContext(InMemoryAccessSettings settings, StubDatabaseUpdater? database = null, IServerAccount? server = null)
    {
        var context = AppServices.NewContext();
        context.Services.AddSingleton<IAccessSettingsRepository>(settings);
        database ??= new StubDatabaseUpdater();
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
        await panel.WaitForAssertionAsync(() => panel.Find(".caption").TextContent.Should().StartWith("TinapayanSMS cannot sign in to PostgreSQL on this computer yet."));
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

        await panel.WaitForAssertionAsync(() => panel.Find(".caption").TextContent.Should().StartWith("TinapayanSMS's database is on office-pc."));
        panel.Find("label").TextContent.Should().Be("tinapayansms's Password");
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

    [Test]
    public async Task Locking_the_window_closes_a_question_and_a_password_being_changed()
    {
        await using var context = NewContext(new InMemoryAccessSettings());
        var appLock = context.Services.GetRequiredService<AppLock>();
        var confirmations = context.Services.GetRequiredService<Confirmations>();
        var prompts = context.Services.GetRequiredService<Prompts>();
        appLock.Unlock();
        var layout = context.Render<MainLayout>();
        var save = confirmations.AskAboutUnsavedChangesAsync("Save changes to SO-0001?");
        var password = prompts.ChangePasswordAsync(new PasswordPromptRequest("Change Password", AsksCurrent: true, 6, _ => Task.FromResult(false)));

        await context.Renderer.Dispatcher.InvokeAsync(appLock.Lock);

        await layout.WaitForAssertionAsync(() => prompts.Request.Should().BeNull("it would stay over the sign-in panel"));
        await password.WaitAsync(TimeSpan.FromSeconds(10));
        (await save.WaitAsync(TimeSpan.FromSeconds(10))).Should().Be(Tinapayan.Shared.Presentation.Screens.UnsavedChangesAnswer.Cancel);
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
