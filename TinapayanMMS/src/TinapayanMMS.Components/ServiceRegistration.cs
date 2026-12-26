using Microsoft.Extensions.DependencyInjection.Extensions;
using Serilog;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Services;
using Tinapayan.Shared.Presentation.App;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Components.App;
using TinapayanMMS.Client;
using TinapayanMMS.Client.Connection;
using TinapayanMMS.Components.Layout;
using TinapayanMMS.Components.Printing;
using TinapayanMMS.Components.Shared;
using TinapayanMMS.Components.Vim;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.Items;
using TinapayanMMS.Presentation.Printing;
using TinapayanMMS.Presentation.MaterialTransfers;
using TinapayanMMS.Presentation.Purchasing;
using TinapayanMMS.Presentation.Reports;
using TinapayanMMS.Presentation.Settings;
using TinapayanMMS.Presentation.Shared;
using TinapayanMMS.Presentation.StockControl;
using TinapayanMMS.Presentation.StockReturns;
using TinapayanMMS.Presentation.Suppliers;

namespace TinapayanMMS.Components;

/// <summary>
/// The app's composition root (docs/adr/0010): what the screens need, registered once for the window. The screen states
/// are scoped, one set per page the web view loads, so a reload builds them afresh; what outlives a page (the lock, the
/// view state) is a singleton. The use cases are TinapayanMMS.Client's, over HTTPS to MMS Server (docs/adr/0002): nothing
/// here reaches the database.
/// </summary>
public static class ServiceRegistration
{
    public static IServiceCollection AddTinapayanMMS(this IServiceCollection services, IConfiguration configuration, string viewStateFile)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        // One store for the process, so its lock covers every page the web view loads.
        services.AddSingleton<IViewStateStore>(new JsonViewStateStore(viewStateFile));
        services.AddSingleton(Log.Logger);

        // The use cases over HTTPS to MMS Server (docs/adr/0002), at the address the install set, its certificate pinned
        // (docs/adr/0003): one connection and one sign-in for the process.
        services.AddTinapayanMMSClient(ServerOptionsOf(configuration));
        services.AddSingleton<IServerLink, ServerLink>();
        services.AddSingleton<CurrentUserState>();
        services.AddScoped<SignInState>();
        services.AddScoped<MyAccountState>();
        services.AddScoped<UsersState>();
        services.AddScoped<ServerSessionsState>();
        services.AddScoped<ServerBackupsState>();
        services.AddScoped<MasterResetState>();
        services.AddScoped<ConnectedAppsState>();
        services.AddScoped<ResetAnnouncer>();
        services.AddScoped<UnitsOfMeasureState>();
        services.AddScoped<CategoriesState>();
        services.AddScoped<LocationsState>();
        services.AddScoped<DepartmentsState>();
        services.AddScoped<TaxingSchemesState>();
        services.AddScoped<StoresState>();
        services.AddScoped<SuppliersState>();
        services.AddScoped<ItemLookupEditors>();
        services.AddScoped<ItemsState>();
        services.AddScoped<DataState>();
        services.AddScoped<PurchaseOrderEditors>();
        services.AddScoped<PurchaseOrdersState>();
        services.AddScoped<Transferring>();
        services.AddScoped<MaterialTransfersState>();
        services.AddScoped<StockReturnsState>();
        services.AddScoped<StockAdjustmentServices>();
        services.AddScoped<WastageState>();
        services.AddScoped<AdjustmentsState>();
        services.AddScoped<CountSheetServices>();
        services.AddScoped<CountSheetsState>();
        services.AddScoped<StockTransfersState>();
        services.AddScoped<ReportsState>();
        services.AddScoped<BackupWatchState>();
        services.AddScoped<QuickFindState>();
        services.AddScoped<HomeState>();

        // The screens whose forms the window has tabs for, and asks about as it closes.
        services.AddRecordView<ItemsState, ItemForm>("items");
        services.AddRecordView<PurchaseOrdersState, PurchaseOrderForm>("purchase-orders");
        services.AddRecordView<MaterialTransfersState, MaterialTransferForm>("material-transfers");
        services.AddRecordView<StockReturnsState, StockReturnForm>("returns");
        services.AddRecordView<WastageState, StockAdjustmentForm>("stock-control/wastage");
        services.AddRecordView<AdjustmentsState, StockAdjustmentForm>("stock-control/adjustments");
        services.AddRecordView<CountSheetsState, CountSheetForm>("stock-control/counts");
        services.AddRecordView<StockTransfersState, StockTransferForm>("stock-control/transfers");
        services.AddScoped<IOpenForms>(provider => provider.GetRequiredService<SuppliersState>());
        services.AddScoped<IWorkspaceView, SuppliersWorkspaceView>();
        services.TryAddSingleton(TimeProvider.System);

        services.AddScoped<MainWindowState>();
        services.AddScoped<MainMenuState>();
        services.AddScoped<WorkspaceState>();

        // Whether the window is locked, one for the process, so the page loading again keeps it.
        services.AddSingleton(new AppLock(TimeProvider.System));

        // The Vim keys, for this page: ticking the box in Settings → Keyboard turns them on or off at once.
        services.AddScoped(provider => new KeyboardState(
            provider.GetRequiredService<IViewStateStore>(), provider.GetRequiredService<VimKeysState>().Set));

        services.AddScreenReloads<ChangeReloads>();
        services.AddScreenReloads<DayReloads>();
        services.AddSharedComponents<VimKeysState>("TinapayanMMS", "A form or an item has changes you haven't saved.");
        services.AddSettingsDialog(Pages.Settings.SettingsPages.All);
        services.AddAbout(viewStateFile);
        services.AddSingleton<IAboutPart, ServerAboutPart>();

        // The web view's own print dialog.
        services.AddScoped<IPagePrinter, WebViewPagePrinter>();
        services.AddScoped<PrintPreviews>();
        services.AddScoped<PrintPage>();
        services.AddScoped<PrintingState>();

        return services;
    }

    /// <summary>
    /// A record view at <paramref name="address"/>: its records have tabs in the window (WorkspaceState), which asks about each one's
    /// unsaved changes as it closes (UnsavedChangesGuard).
    /// </summary>
    private static void AddRecordView<TView, TForm>(this IServiceCollection services, string address)
        where TView : RecordViewState<TForm>
        where TForm : ScreenState, ITabForm, IDisposable
    {
        services.AddScoped<IOpenForms>(provider => provider.GetRequiredService<TView>());
        services.AddScoped<IWorkspaceView>(provider => new RecordWorkspaceView<TForm>(address, provider.GetRequiredService<TView>()));
    }

    /// <summary>The server the app talks to: Server:Address and Server:Fingerprint, from installation.ini or appsettings.json.</summary>
    public static ServerOptions ServerOptionsOf(IConfiguration configuration) =>
        new(new Uri(configuration["Server:Address"] ?? ServerOptions.DefaultAddress), configuration["Server:Fingerprint"]);
}
