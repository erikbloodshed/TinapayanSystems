using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Components.App;
using Tinapayan.Shared.Components.Controls;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.Settings;
using TinapayanMMS.Components.Tests.Fixtures;
using TinapayanMMS.Components.Vim;

namespace TinapayanMMS.Components.Tests;

/// <summary>ServiceRegistration.AddTinapayanMMS: everything the window's pages ask for is registered, and scoped where it must be.</summary>
public class ServiceRegistrationTests
{
    [Test]
    public async Task The_shell_view_model_has_the_business_heading()
    {
        await using var context = AppServices.NewContext();

        var state = context.Services.GetRequiredService<MainWindowState>();

        // An independent literal, not just internal consistency with Title: this would still pass if Heading derived
        // correctly from a Title that was itself wrong.
        state.Title.Should().Be("Tinapayan Festival Bakeshoppe — Materials Management");
        state.Heading.Should().Be(state.Title.ToUpperInvariant());
    }

    [Test]
    [Arguments(typeof(MainWindowState))]
    [Arguments(typeof(KeyboardState))]
    [Arguments(typeof(Notices))]
    [Arguments(typeof(Confirmations))]
    [Arguments(typeof(Prompts))]
    [Arguments(typeof(UnsavedChangesGuard))]
    [Arguments(typeof(IPagePrinter))]
    [Arguments(typeof(VimKeysState))]
    public async Task Every_screens_services_resolve(Type service)
    {
        await using var context = AppServices.NewContext();

        // Building each one checks that everything its constructor asks for is registered.
        context.Services.GetRequiredService(service).Should().NotBeNull();
    }

    [Test]
    public async Task Every_record_view_is_asked_about_its_unsaved_tabs_as_the_window_closes()
    {
        await using var context = AppServices.NewContext();
        var registered = typeof(ServiceRegistration).Assembly.GetReferencedAssemblies()
            .Select(System.Reflection.Assembly.Load)
            .SelectMany(a => a.GetExportedTypes())
            .Where(t => t is { IsClass: true, IsAbstract: false } && IsRecordView(t))
            .ToList();

        var asked = context.Services.GetServices<Tinapayan.Shared.Presentation.Screens.IOpenForms>().Select(v => v.GetType()).ToList();

        registered.Should().NotBeEmpty();
        // Suppliers' one form and the Settings page showing can hold changes as well.
        asked.Should().BeEquivalentTo([.. registered, typeof(TinapayanMMS.Presentation.Suppliers.SuppliersState), typeof(Tinapayan.Shared.Components.Settings.SettingsSections)], "a record view whose tabs are not asked about lets the window close over their unsaved changes");
    }

    // A record view, directly or through a base of its own (the Wastage and Adjustments views share one).
    private static bool IsRecordView(Type type)
    {
        for (var b = type.BaseType; b is not null; b = b.BaseType)
        {
            if (b.IsGenericType && b.GetGenericTypeDefinition() == typeof(Presentation.Shared.RecordViewState<>))
            {
                return true;
            }
        }

        return false;
    }

    [Test]
    public async Task Each_page_the_window_loads_gets_its_own_screens()
    {
        await using var context = AppServices.NewContext();

        // A scope is a page the web view loads: a reload (after a restore) must build every screen afresh.
        using var firstPage = context.Services.CreateScope();
        using var reloaded = context.Services.CreateScope();

        var first = firstPage.ServiceProvider.GetRequiredService<MainWindowState>();
        first.Should().BeSameAs(firstPage.ServiceProvider.GetRequiredService<MainWindowState>());
        first.Should().NotBeSameAs(reloaded.ServiceProvider.GetRequiredService<MainWindowState>());
    }

    [Test]
    public async Task Ticking_the_keyboard_box_turns_the_vim_keys_on_for_the_page()
    {
        await using var context = AppServices.NewContext();
        var keys = context.Services.GetRequiredService<VimKeysState>();
        var changes = 0;
        keys.Changed += () => changes++;
        keys.IsOn.Should().BeFalse("they are off until the Windows user turns them on");

        context.Services.GetRequiredService<KeyboardState>().IsVimKeysOn = true;

        keys.IsOn.Should().BeTrue();
        changes.Should().Be(1);
    }
}
