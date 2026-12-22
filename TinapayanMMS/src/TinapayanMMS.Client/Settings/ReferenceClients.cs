using System.Text.Json.Serialization.Metadata;
using TinapayanMMS.Client.Connection;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Suppliers;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.Client.Settings;

/// <summary>One of Settings' tables over the wire: read with GET, saved with POST of its changes.</summary>
public abstract class LookupTableClient<TItem>(
    ServerConnection server, string path, JsonTypeInfo<IReadOnlyList<TItem>> listType, JsonTypeInfo<LookupTableChanges<TItem>> changesType)
    : ILookupTableEditor<TItem>
    where TItem : class
{
    public Task<IReadOnlyList<TItem>> GetAllAsync(CancellationToken cancellationToken) => server.GetAsync(path, listType, cancellationToken);

    public Task SaveAsync(LookupTableChanges<TItem> changes, CancellationToken cancellationToken) => server.PostAsync(path, changes, changesType, cancellationToken);
}

/// <summary>IUnitOfMeasureEditor over the wire: <c>/api/v1/settings/units</c>.</summary>
public sealed class UnitOfMeasureEditorClient(ServerConnection server)
    : LookupTableClient<UnitOfMeasureDetail>(server, "/api/v1/settings/units", WireJson.Default.IReadOnlyListUnitOfMeasureDetail, WireJson.Default.LookupTableChangesUnitOfMeasureDetail),
      IUnitOfMeasureEditor;

/// <summary>ICategoryEditor over the wire: <c>/api/v1/settings/categories</c>.</summary>
public sealed class CategoryEditorClient(ServerConnection server)
    : LookupTableClient<CategoryDetail>(server, "/api/v1/settings/categories", WireJson.Default.IReadOnlyListCategoryDetail, WireJson.Default.LookupTableChangesCategoryDetail),
      ICategoryEditor;

/// <summary>ILocationEditor over the wire: <c>/api/v1/settings/locations</c>.</summary>
public sealed class LocationEditorClient(ServerConnection server)
    : LookupTableClient<LocationDetail>(server, "/api/v1/settings/locations", WireJson.Default.IReadOnlyListLocationDetail, WireJson.Default.LookupTableChangesLocationDetail),
      ILocationEditor;

/// <summary>ITaxingSchemeEditor over the wire: <c>/api/v1/settings/taxing-schemes</c>.</summary>
public sealed class TaxingSchemeEditorClient(ServerConnection server)
    : LookupTableClient<TaxingSchemeDetail>(server, "/api/v1/settings/taxing-schemes", WireJson.Default.IReadOnlyListTaxingSchemeDetail, WireJson.Default.LookupTableChangesTaxingSchemeDetail),
      ITaxingSchemeEditor;

/// <summary>IDepartmentEditor over the wire: <c>/api/v1/settings/departments</c>.</summary>
public sealed class DepartmentEditorClient(ServerConnection server)
    : LookupTableClient<DepartmentDetail>(server, "/api/v1/settings/departments", WireJson.Default.IReadOnlyListDepartmentDetail, WireJson.Default.LookupTableChangesDepartmentDetail),
      IDepartmentEditor;

/// <summary>IStoresSettingsEditor over the wire: <c>/api/v1/settings/stores</c>.</summary>
public sealed class StoresSettingsEditorClient(ServerConnection server) : IStoresSettingsEditor
{
    public Task<StoresSettingsDetail> GetAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/settings/stores", WireJson.Default.StoresSettingsDetail, cancellationToken);

    public Task SaveAsync(StoresSettingsDetail settings, CancellationToken cancellationToken) =>
        server.PutAsync("/api/v1/settings/stores", settings, WireJson.Default.StoresSettingsDetail, cancellationToken);
}

/// <summary>IPrintSettingsEditor over the wire: <c>/api/v1/settings/printing</c>.</summary>
public sealed class PrintSettingsEditorClient(ServerConnection server) : IPrintSettingsEditor
{
    public Task<PrintSettingsDetail> GetAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/settings/printing", WireJson.Default.PrintSettingsDetail, cancellationToken);

    public Task SaveAsync(PrintSettingsDetail settings, CancellationToken cancellationToken) =>
        server.PutAsync("/api/v1/settings/printing", settings, WireJson.Default.PrintSettingsDetail, cancellationToken);
}

/// <summary>ISupplierEditor over the wire: <c>/api/v1/suppliers</c>.</summary>
public sealed class SupplierEditorClient(ServerConnection server) : ISupplierEditor
{
    public Task<IReadOnlyList<SupplierDetail>> ListAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/suppliers", WireJson.Default.IReadOnlyListSupplierDetail, cancellationToken);

    public Task<IReadOnlyList<SupplierOrder>> GetOrdersAsync(int supplierId, CancellationToken cancellationToken) =>
        server.GetAsync(FormattableString.Invariant($"/api/v1/suppliers/{supplierId}/orders"), WireJson.Default.IReadOnlyListSupplierOrder, cancellationToken);

    public async Task<int> SaveAsync(SupplierSaveRequest request, CancellationToken cancellationToken) =>
        (int)(await server.PostAsync("/api/v1/suppliers", request, WireJson.Default.SupplierSaveRequest, WireJson.Default.IdResult, cancellationToken)).Id;
}
