using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Services;
using Tinapayan.Shared.Presentation.App;
using Tinapayan.Shared.Components.App;
using Tinapayan.Shared.Components.Controls;
using TinapayanSMS.ApplicationCore.Interfaces;
using TinapayanSMS.Infrastructure;
using TinapayanSMS.Presentation.App;
using TinapayanSMS.Presentation.Settings;
using TinapayanSMS.Presentation.Customers;
using TinapayanSMS.Presentation.Products;
using TinapayanSMS.Presentation.Reports;
using TinapayanSMS.Presentation.SalesOrders;
using TinapayanSMS.Components.Tests.Fixtures;
using TinapayanSMS.Components.Vim;

namespace TinapayanSMS.Components.Tests;

/// <summary>ServiceRegistration.AddTinapayanSMS: everything the window's pages ask for is registered, and scoped where it must be.</summary>
public class ServiceRegistrationTests
{
    [Test]
    public async Task The_context_factory_uses_the_configured_connection_string()
    {
        await using var context = AppServices.NewContext();

        var factory = context.Services.GetRequiredService<IDbContextFactory<TinapayanSMSDbContext>>();
        await using var dbContext = await factory.CreateDbContextAsync(TestContext.Current!.Execution.CancellationToken);

        dbContext.Database.GetConnectionString().Should().StartWith(AppServices.ConnectionString, "EF Core only adds its application name after it");
    }

    [Test]
    public async Task The_window_has_the_business_heading()
    {
        await using var context = AppServices.NewContext();

        var state = context.Services.GetRequiredService<MainWindowState>();

        // An independent literal, not just internal consistency with Title: this would still pass if Heading derived
        // correctly from a Title that was itself wrong.
        state.Title.Should().Be("Tinapayan Festival Bakeshoppe — Sales Orders");
        state.Heading.Should().Be(state.Title.ToUpperInvariant());
    }

    [Test]
    [Arguments(typeof(MainWindowState))]
    [Arguments(typeof(SalesOrdersState))]
    [Arguments(typeof(CustomersState))]
    [Arguments(typeof(ProductsState))]
    [Arguments(typeof(ReportsState))]
    [Arguments(typeof(SalesSettingsState))]
    [Arguments(typeof(ISalesOrderRepository))]
    [Arguments(typeof(ICustomerRepository))]
    [Arguments(typeof(IProductRepository))]
    [Arguments(typeof(ISalesSettingsRepository))]
    [Arguments(typeof(KeyboardState))]
    [Arguments(typeof(SecurityState))]
    [Arguments(typeof(DatabaseBackupsState))]
    [Arguments(typeof(AppLock))]
    [Arguments(typeof(SignInState))]
    [Arguments(typeof(DatabaseReadiness))]
    [Arguments(typeof(AutomaticBackups))]
    [Arguments(typeof(IDatabaseBackups))]
    [Arguments(typeof(IDatabaseUpdater))]
    [Arguments(typeof(IAccessSettingsRepository))]
    [Arguments(typeof(AppStatus))]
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
    public async Task The_backups_at_the_start_and_every_hour_are_started_with_the_app()
    {
        await using var context = AppServices.NewContext();

        context.Services.GetServices<IHostedService>().Should().ContainSingle().Which.Should().BeOfType<StartupTasks>();
    }

    [Test]
    public async Task Each_page_the_window_loads_gets_its_own_screens_and_shares_the_lock()
    {
        await using var context = AppServices.NewContext();

        // A scope is a page the web view loads: a reload must build every screen afresh, while the lock is the
        // process's.
        using var firstPage = context.Services.CreateScope();
        using var reloaded = context.Services.CreateScope();

        var first = firstPage.ServiceProvider.GetRequiredService<SalesOrdersState>();
        first.Should().BeSameAs(firstPage.ServiceProvider.GetRequiredService<SalesOrdersState>());
        first.Should().NotBeSameAs(reloaded.ServiceProvider.GetRequiredService<SalesOrdersState>());
        firstPage.ServiceProvider.GetRequiredService<AppLock>()
            .Should().BeSameAs(reloaded.ServiceProvider.GetRequiredService<AppLock>());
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
