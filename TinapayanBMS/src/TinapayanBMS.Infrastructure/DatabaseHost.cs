using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.ApplicationCore.Sms;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Infrastructure.Rms;
using TinapayanBMS.Infrastructure.Sms;

namespace TinapayanBMS.Infrastructure;

/// <summary>
/// The app's database, every repository and what reaches TinapayanRMS, registered the one way: the window's host
/// (TinapayanBMS.Components' ServiceRegistration) calls it, as TinapayanRMS's app and servers call theirs.
/// </summary>
public static class DatabaseHost
{
    /// <summary>The database and the repositories, on <paramref name="configuration"/>'s ConnectionStrings:Default.</summary>
    public static IServiceCollection AddTinapayanBMSDatabase(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Missing 'ConnectionStrings:Default' configuration value.");

        // A factory, not AddDbContext: screen states outlive any one operation (one set for each page the app's web view
        // loads), so there's no natural request scope to hand a single DbContext to. Each repository call creates and
        // disposes its own short-lived context instead, which also makes concurrent calls from different screens safe.
        services.AddDbContextFactory<TinapayanBMSDbContext>(options => TinapayanBMSDbContext.Configure(options, connectionString));

        services.AddSingleton<IAccessSettingsRepository, AccessSettingsRepository>();
        services.AddSingleton<IBatchSheetRepository, BatchSheetRepository>();
        services.AddSingleton<IComponentGroupRepository, ComponentGroupRepository>();
        services.AddSingleton<IDailyCheckRepository, DailyCheckRepository>();
        services.AddSingleton<IStoreRepository, StoreRepository>();
        services.AddSingleton<IStaffRepository, StaffRepository>();
        services.AddSingleton<IStockRepository, StockRepository>();
        services.AddSingleton<IMaterialRequirementRepository, MaterialRequirementRepository>();
        services.AddSingleton<IPurchaseRepository, PurchaseRepository>();
        services.AddSingleton<IRequisitionRepository, RequisitionRepository>();
        services.AddSingleton<IProductRuleRepository, ProductRuleRepository>();
        services.AddSingleton<IProductionOrderRepository, ProductionOrderRepository>();
        services.AddSingleton<IStandingOrderRepository, StandingOrderRepository>();
        services.AddSingleton<ISavedBatchRepository, SavedBatchRepository>();
        services.AddSingleton<IOrderSettingsRepository, OrderSettingsRepository>();
        services.AddSingleton<IMixLinePartRepository, MixLinePartRepository>();
        services.AddSingleton<IPackRepository, PackRepository>();
        services.AddSingleton<IPrintSettingsRepository, PrintSettingsRepository>();
        services.AddSingleton<IRecipeCopyRepository, RecipeCopyRepository>();
        services.AddSingleton<ISavedPlanRepository, SavedPlanRepository>();

        // One HttpClient for the app's life, as HttpClient is meant to be used; its connections are renewed every few
        // minutes, so a change of the RMS PC's address on the network is picked up. Each call has its own timeout
        // (RmsRecipeClient.Timeout).
        services.AddSingleton(new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
        {
            Timeout = Timeout.InfiniteTimeSpan,
        });
        services.AddSingleton<IRmsRecipeSource, RmsRecipeClient>();
        services.AddSingleton<RmsSync>();
        services.AddSingleton<ISmsOrderSource, SmsOrderClient>();
        services.AddSingleton<SmsOrderImport>();
        services.AddSingleton(TimeProvider.System);

        return services;
    }
}
