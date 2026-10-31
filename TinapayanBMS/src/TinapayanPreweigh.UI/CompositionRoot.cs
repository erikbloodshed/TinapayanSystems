using System.Net.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using TinapayanPreweigh.ApplicationCore.Interfaces;
using TinapayanPreweigh.ApplicationCore.Rms;
using TinapayanPreweigh.Infrastructure;
using TinapayanPreweigh.Infrastructure.Repositories;
using TinapayanPreweigh.Infrastructure.Rms;
using TinapayanPreweigh.Infrastructure.Services;
using TinapayanPreweigh.UI.ViewModels;
using TinapayanPreweigh.UI.Views;
using TinapayanPreweigh.UI.Vim;

namespace TinapayanPreweigh.UI;

/// <summary>
/// Builds the app's DI host. Split out from App.xaml.cs so tests can build and resolve from it without starting the WPF
/// application.
/// </summary>
public static class CompositionRoot
{
    public static IHostBuilder CreateHostBuilder(string[] args)
    {
        ReactiveUIBootstrapper.EnsureInitialized();

        return new HostBuilder()
            .ConfigureAppConfiguration(config =>
            {
                config.SetBasePath(AppContext.BaseDirectory);
                config.AddJsonFile("appsettings.json", optional: false, reloadOnChange: false);
            })
            .ConfigureServices((context, services) =>
            {
                var connectionString = context.Configuration.GetConnectionString("Default")
                    ?? throw new InvalidOperationException("Missing 'ConnectionStrings:Default' configuration value.");

                // A factory, not AddDbContext: ViewModels are singletons with no request scope to hand a context to, so each
                // repository call makes and disposes a short-lived context of its own.
                services.AddDbContextFactory<TinapayanPreweighDbContext>(options => TinapayanPreweighDbContext.Configure(options, connectionString));

                services.AddSingleton<IComponentGroupRepository, ComponentGroupRepository>();
                services.AddSingleton<IGroupAssignmentRepository, GroupAssignmentRepository>();
                services.AddSingleton<IPackRepository, PackRepository>();
                services.AddSingleton<IRecipeCopyRepository, RecipeCopyRepository>();
                services.AddSingleton<ISavedPlanRepository, SavedPlanRepository>();
                services.AddSingleton<ISettingsStore>(new JsonSettingsStore(JsonSettingsStore.DefaultFolder));

                // One HttpClient for the app's life, as HttpClient is meant to be used; its connections are renewed every few
                // minutes, so a change of the RMS PC's address on the network is picked up. Each call has its own timeout
                // (RmsRecipeClient.Timeout).
                services.AddSingleton(new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
                {
                    Timeout = Timeout.InfiniteTimeSpan,
                });
                services.AddSingleton<IRmsRecipeSource, RmsRecipeClient>();
                services.AddSingleton<RmsSync>();

                services.AddSingleton(Log.Logger);
                services.AddSingleton(TimeProvider.System);

                services.AddSingleton<SettingsViewModel>();

                // Ticking the box turns the keys on in the running app as well as keeping the choice.
                services.AddSingleton(provider => new KeyboardSettingsViewModel(
                    provider.GetRequiredService<ISettingsStore>(), on => VimKeys.State.IsEnabled = on));
                services.AddSingleton<SyncViewModel>();
                services.AddSingleton<PlanViewModel>();
                services.AddSingleton<MixesViewModel>();
                services.AddSingleton<GroupsViewModel>();
                services.AddSingleton<PrepareViewModel>();
                services.AddSingleton<PacksViewModel>();
                services.AddSingleton<MainWindow>();
            });
    }
}
