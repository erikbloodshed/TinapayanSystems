using Microsoft.Extensions.DependencyInjection;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Data;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Prices;
using TinapayanMMS.UseCases.Production;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.QuickFind;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Reports;
using TinapayanMMS.UseCases.Requisitions;
using TinapayanMMS.UseCases.Returns;
using TinapayanMMS.UseCases.Rms;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Stock;
using TinapayanMMS.UseCases.StockControl;
using TinapayanMMS.UseCases.Suppliers;

namespace TinapayanMMS.UseCases;

/// <summary>
/// The use cases' implementations, which run on MMS Server alone (docs/adr/0010): registered by the server and by the
/// tests that run them in process, over the repositories Infrastructure registers. The app registers TinapayanMMS.Client's
/// classes behind the same interfaces instead.
/// </summary>
public static class UseCaseRegistration
{
    public static IServiceCollection AddTinapayanMMSUseCases(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<ISignIn, SignIn>();
        services.AddScoped<IMyAccount, MyAccount>();
        services.AddScoped<IUserEditor, UserEditor>();
        services.AddSingleton<BackupRounds>();
        services.AddScoped<IServerSettings, ServerSettings>();
        services.AddScoped<IMasterReset, MasterReset>();
        services.AddScoped<IAppKeys, AppKeys>();
        services.AddScoped<IUnitOfMeasureEditor, UnitOfMeasureEditor>();
        services.AddScoped<ICategoryEditor, CategoryEditor>();
        services.AddScoped<ILocationEditor, LocationEditor>();
        services.AddScoped<IDepartmentEditor, DepartmentEditor>();
        services.AddScoped<IStoresSettingsEditor, StoresSettingsEditor>();
        services.AddScoped<IPrintSettingsEditor, PrintSettingsEditor>();
        services.AddScoped<ISupplierEditor, SupplierEditor>();
        services.AddScoped<IItemQueries, ItemQueries>();
        services.AddScoped<IItemEditor, ItemEditor>();
        services.AddScoped<IRmsSettingsEditor, RmsSettingsEditor>();
        services.AddScoped<IRmsItemImport, RmsItemImport>();
        services.AddScoped<IReceiptQueries, ReceiptQueries>();
        services.AddScoped<IReceiptEditor, ReceiptEditor>();
        services.AddScoped<ReceiptPosting>();
        services.AddScoped<PurchaseOrderReturns>();
        services.AddScoped<IStockQueries, StockQueries>();
        services.AddScoped<IPurchaseOrderQueries, PurchaseOrderQueries>();
        services.AddScoped<IPurchaseOrderEditor, PurchaseOrderEditor>();
        services.AddScoped<IPurchaseOrderStockEditor, PurchaseOrderStockEditor>();
        services.AddScoped<IApprovalQueries, ApprovalQueries>();
        services.AddScoped<ISupplierReturnQueries, SupplierReturnQueries>();
        services.AddScoped<ISupplierReturnEditor, SupplierReturnEditor>();
        services.AddScoped<IRequisitionQueries, RequisitionQueries>();
        services.AddScoped<RequisitionEditor>();
        services.AddScoped<IRequisitionEditor>(provider => provider.GetRequiredService<RequisitionEditor>());
        services.AddScoped<IReleaseQueries, ReleaseQueries>();
        services.AddScoped<IReleaseEditor, ReleaseEditor>();
        services.AddScoped<IStoresReturnQueries, StoresReturnQueries>();
        services.AddScoped<StoresReturnEditor>();
        services.AddScoped<IStoresReturnEditor>(provider => provider.GetRequiredService<StoresReturnEditor>());
        services.AddScoped<IProductionDesk, ProductionDesk>();
        services.AddScoped<IPriceList, PriceList>();
        services.AddScoped<IStockControlQueries, StockControlQueries>();
        services.AddScoped<IReportQueries, ReportQueries>();
        services.AddScoped<IQuickFindQueries, QuickFindQueries>();
        services.AddScoped<RecordTransfers>();
        services.AddScoped<OpeningStock>();
        services.AddScoped<IDataTransfer, DataTransfer>();
        services.AddScoped<IStockAdjustmentQueries, StockAdjustmentQueries>();
        services.AddScoped<IStockAdjustmentEditor, StockAdjustmentEditor>();
        services.AddScoped<ICountSheetQueries, CountSheetQueries>();
        services.AddScoped<ICountSheetEditor, CountSheetEditor>();
        services.AddScoped<IStockTransferQueries, StockTransferQueries>();
        services.AddScoped<IStockTransferEditor, StockTransferEditor>();
        return services;
    }
}
