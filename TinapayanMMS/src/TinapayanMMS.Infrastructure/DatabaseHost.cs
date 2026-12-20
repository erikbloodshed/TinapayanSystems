using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Postgres;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.Infrastructure.Repositories;
using TinapayanMMS.Infrastructure.Services;

namespace TinapayanMMS.Infrastructure;

/// <summary>
/// The database and every repository, registered the one way MMS Server and the tests register them (docs/adr/0008): a
/// singleton factory of short-lived contexts that's also the unit of work, so a use case's writes share one transaction.
/// </summary>
public static class DatabaseHost
{
    public const string ConnectionStringName = "Default";

    public static IServiceCollection AddTinapayanMMSDatabase(this IServiceCollection services, IConfiguration configuration, TimeProvider? clock = null)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException("Missing 'ConnectionStrings:Default' configuration value.");
        var factory = new SharedTransactionDbContextFactory(connectionString, clock);
        services.AddSingleton(factory);
        services.AddSingleton<IDbContextFactory<TinapayanMMSDbContext>>(factory);
        services.AddSingleton<IUnitOfWork>(factory);
        services.AddSingleton<IDatabaseInfo>(new DatabaseInfo(connectionString, TinapayanMMSDbContext.Section));

        services.AddSingleton<IUserRepository, UserRepository>();
        services.AddSingleton<ISessionRepository, SessionRepository>();
        services.AddSingleton<IAppKeyRepository, AppKeyRepository>();
        services.AddSingleton<ISecuritySettingsRepository, SecuritySettingsRepository>();
        services.AddSingleton<IUnitOfMeasureRepository, UnitOfMeasureRepository>();
        services.AddSingleton<ICategoryRepository, CategoryRepository>();
        services.AddSingleton<ILocationRepository, LocationRepository>();
        services.AddSingleton<IDepartmentRepository, DepartmentRepository>();
        services.AddSingleton<ITaxingSchemeRepository, TaxingSchemeRepository>();
        services.AddSingleton<IStoresSettingsRepository, StoresSettingsRepository>();
        services.AddSingleton<IPrintSettingsRepository, PrintSettingsRepository>();
        services.AddSingleton<ISupplierRepository, SupplierRepository>();
        services.AddSingleton<IItemRepository, ItemRepository>();
        services.AddSingleton<IDatabaseReset, DatabaseReset>();
        services.AddSingleton<IStockPoster, StockPoster>();
        services.AddSingleton<IStandardUnitConversion, StandardUnitConversion>();
        services.AddSingleton<IStockReads, StockReads>();
        services.AddSingleton<IReportReads, ReportReads>();
        services.AddSingleton<IFindReads, FindReads>();
        services.AddSingleton<IFormNumberSource, FormNumberSource>();
        services.AddSingleton<IPurchaseOrderRepository, PurchaseOrderRepository>();
        services.AddSingleton<IPurchaseOrderStockRepository, PurchaseOrderStockRepository>();
        services.AddSingleton<IRequisitionRepository, RequisitionRepository>();
        services.AddSingleton<IReleaseRepository, ReleaseRepository>();
        services.AddSingleton<IStoresReturnRepository, StoresReturnRepository>();
        services.AddSingleton<IMaterialTransferRepository, MaterialTransferRepository>();
        services.AddSingleton<IStockReturnRepository, StockReturnRepository>();
        services.AddSingleton<IStockAdjustmentRepository, StockAdjustmentRepository>();
        services.AddSingleton<ICountSheetRepository, CountSheetRepository>();
        services.AddSingleton<IStockTransferRepository, StockTransferRepository>();
        return services;
    }
}
