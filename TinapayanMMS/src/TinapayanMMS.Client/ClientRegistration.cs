using Microsoft.Extensions.DependencyInjection;
using TinapayanMMS.Client.Accounts;
using TinapayanMMS.Client.Changes;
using TinapayanMMS.Client.Connection;
using TinapayanMMS.Client.Data;
using TinapayanMMS.Client.Items;
using TinapayanMMS.Client.Purchasing;
using TinapayanMMS.Client.QuickFind;
using TinapayanMMS.Client.Reports;
using TinapayanMMS.Client.MaterialTransfers;
using TinapayanMMS.Client.Requisitions;
using TinapayanMMS.Client.StockReturns;
using TinapayanMMS.Client.Settings;
using TinapayanMMS.Client.Stock;
using TinapayanMMS.Client.StockControl;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Changes;
using TinapayanMMS.UseCases.Data;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.QuickFind;
using TinapayanMMS.UseCases.Reports;
using TinapayanMMS.UseCases.MaterialTransfers;
using TinapayanMMS.UseCases.Requisitions;
using TinapayanMMS.UseCases.StockReturns;
using TinapayanMMS.UseCases.Returns;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Status;
using TinapayanMMS.UseCases.Stock;
using TinapayanMMS.UseCases.StockControl;
using TinapayanMMS.UseCases.Suppliers;

namespace TinapayanMMS.Client;

/// <summary>
/// The use cases as the app reaches them (docs/adr/0002): each interface the screens hold, over HTTPS to MMS Server. One
/// connection and one session for the process, so the page loading again keeps the sign-in.
/// </summary>
public static class ClientRegistration
{
    public static IServiceCollection AddTinapayanMMSClient(this IServiceCollection services, ServerOptions options)
    {
        services.AddSingleton(options);
        services.AddSingleton<SessionToken>();
        services.AddSingleton<IServerTrust, ViewStateServerTrust>();
        services.AddSingleton(provider => new ServerConnection(
            options, provider.GetRequiredService<IServerTrust>(), provider.GetRequiredService<SessionToken>()));
        AddUseCaseClients(services);
        services.AddSingleton(provider => new ChangeFeedClient(provider.GetRequiredService<ServerConnection>(), provider.GetRequiredService<SessionToken>()));
        services.AddSingleton<IChangeNotices>(provider => provider.GetRequiredService<ChangeFeedClient>());
        return services;
    }

    /// <summary>The use cases' clients alone, over a connection registered already: the tests' in-memory server's.</summary>
    public static IServiceCollection AddUseCaseClients(this IServiceCollection services)
    {
        services.AddSingleton<ISignIn, SignInClient>();
        services.AddSingleton<IMyAccount, MyAccountClient>();
        services.AddSingleton<IUserEditor, UserEditorClient>();
        services.AddSingleton<IServerSettings, ServerSettingsClient>();
        services.AddSingleton<IServerAbout, ServerAboutClient>();
        services.AddSingleton<IAppKeys, AppKeysClient>();
        services.AddSingleton<IMasterReset, MasterResetClient>();
        services.AddSingleton<IUnitOfMeasureEditor, UnitOfMeasureEditorClient>();
        services.AddSingleton<ICategoryEditor, CategoryEditorClient>();
        services.AddSingleton<ILocationEditor, LocationEditorClient>();
        services.AddSingleton<IDepartmentEditor, DepartmentEditorClient>();
        services.AddSingleton<ITaxingSchemeEditor, TaxingSchemeEditorClient>();
        services.AddSingleton<IStoresSettingsEditor, StoresSettingsEditorClient>();
        services.AddSingleton<IPrintSettingsEditor, PrintSettingsEditorClient>();
        services.AddSingleton<ISupplierEditor, SupplierEditorClient>();
        services.AddSingleton<IItemQueries, ItemQueriesClient>();
        services.AddSingleton<IItemEditor, ItemEditorClient>();
        services.AddSingleton<IStockQueries, StockQueriesClient>();
        services.AddSingleton<IPurchaseOrderQueries, PurchaseOrderQueriesClient>();
        services.AddSingleton<IPurchaseOrderEditor, PurchaseOrderEditorClient>();
        services.AddSingleton<IPurchaseOrderStockEditor, PurchaseOrderStockEditorClient>();
        services.AddSingleton<IMaterialTransferQueries, MaterialTransferQueriesClient>();
        services.AddSingleton<IMaterialTransferEditor, MaterialTransferEditorClient>();
        services.AddSingleton<IStockReturnQueries, StockReturnQueriesClient>();
        services.AddSingleton<IStockReturnEditor, StockReturnEditorClient>();
        services.AddSingleton<IRequisitionQueries, RequisitionQueriesClient>();
        services.AddSingleton<IRequisitionEditor, RequisitionEditorClient>();
        services.AddSingleton<IReleaseQueries, ReleaseQueriesClient>();
        services.AddSingleton<IReleaseEditor, ReleaseEditorClient>();
        services.AddSingleton<IStoresReturnQueries, StoresReturnQueriesClient>();
        services.AddSingleton<IStoresReturnEditor, StoresReturnEditorClient>();
        services.AddSingleton<IStockControlQueries, StockControlQueriesClient>();
        services.AddSingleton<IReportQueries, ReportQueriesClient>();
        services.AddSingleton<IDataTransfer, DataTransferClient>();
        services.AddSingleton<IQuickFindQueries, QuickFindQueriesClient>();
        services.AddSingleton<IStockAdjustmentQueries, StockAdjustmentQueriesClient>();
        services.AddSingleton<IStockAdjustmentEditor, StockAdjustmentEditorClient>();
        services.AddSingleton<ICountSheetQueries, CountSheetQueriesClient>();
        services.AddSingleton<ICountSheetEditor, CountSheetEditorClient>();
        services.AddSingleton<IStockTransferQueries, StockTransferQueriesClient>();
        services.AddSingleton<IStockTransferEditor, StockTransferEditorClient>();
        return services;
    }
}
