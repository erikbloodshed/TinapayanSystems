using Microsoft.Extensions.Hosting.WindowsServices;
using Tinapayan.Shared.Core.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Infrastructure;
using TinapayanMMS.Infrastructure.Services;
using TinapayanMMS.Server.Backups;
using TinapayanMMS.Server.Certificates;
using TinapayanMMS.Server.Changes;
using TinapayanMMS.Server.Discovery;
using TinapayanMMS.Server.Endpoints;
using TinapayanMMS.Server.Errors;
using TinapayanMMS.Server.Sessions;
using TinapayanMMS.UseCases;
using TinapayanMMS.UseCases.Changes;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.Server;

/// <summary>
/// MMS Server's host (docs/adr/0002, docs/plan/server.md): the database and the use cases behind HTTPS endpoints, each
/// request's session, and the failures as status codes. Built the same way by Program and by the tests' in-memory server
/// (Server.Tests). Run as a Windows service once installed, as a console app in development.
/// </summary>
public static class ServerHost
{
    /// <summary>The shop's server folder, where Setup-Server.ps1 puts the service's settings, password file and certificate.</summary>
    public static string ServiceDataFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "TinapayanMMS", "Server");

    /// <summary>Where the server keeps its certificate and log: ProgramData's for the service, the developer's own otherwise.</summary>
    public static string DataFolder(IConfiguration configuration) =>
        configuration["Server:DataFolder"]
        ?? (WindowsServiceHelpers.IsWindowsService()
            ? ServiceDataFolder
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TinapayanMMS", "Server-dev"));

    /// <summary>
    /// Where the backups go: Backups:Folder, or else beside the data folder, so the service's are
    /// %ProgramData%\TinapayanMMS\Backups, which only the service and administrators can reach (Setup-Server.ps1), and a
    /// server run by hand keeps its own in the developer's folder, apart from the shop's.
    /// </summary>
    public static string BackupsFolder(IConfiguration configuration) =>
        configuration["Backups:Folder"] ?? Path.GetFullPath(Path.Combine(DataFolder(configuration), "..", "Backups"));

    /// <summary>
    /// The server run until it's stopped. One stopped as it starts is then stopped like any other: by Windows, as setup puts
    /// a failed install back (docs/adr/0031) or while it waits for PostgreSQL, or by itself, with a database it can't make
    /// ready (DatabaseBeforeServing). Windows is told so before the program ends: it takes one that ends without a word for
    /// a crash, whose report keeps its files held a while, and starts it again.
    /// </summary>
    public static async Task RunAsync(IHost host)
    {
        await using var ending = (IAsyncDisposable)host;
        var stopping = host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping;
        try
        {
            await host.StartAsync();
        }
        catch (Exception) when (stopping.IsCancellationRequested)
        {
            // Stopped before it had started, the host having logged why: stopped below, as any other.
        }

        try
        {
            await host.WaitForShutdownAsync();
        }
        catch (OperationCanceledException)
        {
            // One of its services took longer to stop than it may: it ends all the same.
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Maintainability", "CA1506:Avoid excessive class coupling", Justification = "A composition root couples to everything it registers, by design.")]
    public static WebApplication Build(string[] args, Action<WebApplicationBuilder>? configure = null)
    {
        var settings = ServerCommands.SettingsIn(args);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = settings,
            ContentRootPath = AppContext.BaseDirectory,
        });
        builder.Configuration.AddJsonFile("server.json", optional: true);

        // The PC's own settings, which Setup-Server.ps1 writes beside the certificate: the database's connection, with the
        // service's own password file. A run given its data folder (setup's, or a test copy of the server, docs/adr/0031)
        // reads that folder's, never the shop's.
        var givenDataFolder = new ConfigurationBuilder().AddEnvironmentVariables().AddCommandLine(settings).Build()["Server:DataFolder"];
        builder.Configuration.AddJsonFile(Path.Combine(givenDataFolder ?? ServiceDataFolder, "server.json"), optional: true);

        // What a run sets for itself (ConnectionStrings__Default, --Server:DataFolder) wins over both files.
        builder.Configuration.AddEnvironmentVariables();
        builder.Configuration.AddCommandLine(settings);
        builder.Host.UseWindowsService(options => options.ServiceName = "TinapayanMMSServer");

        // The tests' in-memory server sets its own database and folders before anything reads them.
        configure?.Invoke(builder);
        builder.WebHost.ConfigureKestrel(kestrel => kestrel.ConfigureHttpsDefaults(https =>
            https.ServerCertificate = ServerCertificate.LoadOrCreate(DataFolder(builder.Configuration))));

        var services = builder.Services;
        services.ConfigureHttpJsonOptions(json =>
        {
            json.SerializerOptions.TypeInfoResolverChain.Insert(0, WireJson.Default);
            json.SerializerOptions.TypeInfoResolverChain.Insert(1, StockWireJson.Default);
            json.SerializerOptions.TypeInfoResolverChain.Insert(2, PurchasingWireJson.Default);
            json.SerializerOptions.TypeInfoResolverChain.Insert(3, TransfersWireJson.Default);
            json.SerializerOptions.TypeInfoResolverChain.Insert(4, StockControlWireJson.Default);
            json.SerializerOptions.TypeInfoResolverChain.Insert(5, ReportsWireJson.Default);
            json.SerializerOptions.TypeInfoResolverChain.Insert(6, DataWireJson.Default);
            json.SerializerOptions.TypeInfoResolverChain.Insert(7, FindWireJson.Default);
            json.SerializerOptions.TypeInfoResolverChain.Insert(8, ProductionWireJson.Default);
        });
        services.AddHttpContextAccessor();
        services.AddTinapayanMMSDatabase(builder.Configuration);
        services.AddBackups(builder.Configuration);
        services.AddSingleton<IDatabaseUpdater>(provider => new DatabaseUpdater(
            provider.GetRequiredService<Microsoft.EntityFrameworkCore.IDbContextFactory<TinapayanMMSDbContext>>(),
            provider.GetRequiredService<DatabaseBackups>(),
            builder.Configuration["Database:MoveFrom"]));
        services.AddTinapayanMMSUseCases();
        services.AddCallers();
        services.AddSignalR().AddJsonProtocol(json => json.PayloadSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
        services.AddSingleton<IChangeFeed, HubChangeFeed>();

        // Setup's question on the shop's network, answered by the service (docs/adr/0030).
        services.AddSingleton<DiscoveryResponder>();
        services.AddHostedService(provider => provider.GetRequiredService<DiscoveryResponder>());

        var app = builder.Build();
        app.UseApiErrors();
        app.UseStatusCodePages(async status =>
        {
            if (status.HttpContext.Response.StatusCode == StatusCodes.Status401Unauthorized)
            {
                await ApiErrors.WriteAsync(status.HttpContext, StatusCodes.Status401Unauthorized, new ApiError(NotSignedInException.EndedText, ApiErrorKind.NotSignedIn));
            }
        });
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapStatus();
        app.MapAccounts();
        app.MapServerSettings();
        app.MapReferenceData();
        app.MapItems();
        app.MapStock();
        app.MapPurchasing();
        app.MapMaterialTransfers();
        app.MapStockReturns();
        app.MapStockControl();
        app.MapReports();
        app.MapData();
        app.MapProduction();
        app.MapPriceList();
        app.MapHub<ChangesHub>(ChangesHub.Path);
        return app;
    }
}
