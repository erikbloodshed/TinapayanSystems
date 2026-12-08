using TinapayanMMS.Client.Connection;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Rms;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.Client.Items;

/// <summary>IItemQueries over the wire: <c>/api/v1/items</c>.</summary>
public sealed class ItemQueriesClient(ServerConnection server) : IItemQueries
{
    public Task<IReadOnlyList<ItemSummary>> ListAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/items", StockWireJson.Default.IReadOnlyListItemSummary, cancellationToken);

    public Task<ItemDetail> GetAsync(int id, CancellationToken cancellationToken) =>
        server.GetAsync(FormattableString.Invariant($"/api/v1/items/{id}"), StockWireJson.Default.ItemDetail, cancellationToken);

    public Task<ItemChoices> GetChoicesAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/items/choices", StockWireJson.Default.ItemChoices, cancellationToken);

    public Task<TextResult> NextCodeAsync(int categoryId, CancellationToken cancellationToken) =>
        server.GetAsync(FormattableString.Invariant($"/api/v1/items/next-code/{categoryId}"), StockWireJson.Default.TextResult, cancellationToken);

    public Task<IReadOnlyList<SupplierCatalogLine>> GetCatalogAsync(int supplierId, CancellationToken cancellationToken) =>
        server.GetAsync(FormattableString.Invariant($"/api/v1/suppliers/{supplierId}/catalog"), StockWireJson.Default.IReadOnlyListSupplierCatalogLine, cancellationToken);
}

/// <summary>IItemEditor over the wire: <c>/api/v1/items</c>.</summary>
public sealed class ItemEditorClient(ServerConnection server) : IItemEditor
{
    public async Task<int> SaveAsync(ItemSaveRequest request, CancellationToken cancellationToken) =>
        (int)(await server.PostAsync("/api/v1/items", request, StockWireJson.Default.ItemSaveRequest, StockWireJson.Default.IdResult, cancellationToken)).Id;

    public Task RenameAsync(ItemRename rename, CancellationToken cancellationToken) =>
        server.PostAsync("/api/v1/items/rename", rename, StockWireJson.Default.ItemRename, cancellationToken);

    public Task MoveAsync(ItemMoves moves, CancellationToken cancellationToken) =>
        server.PostAsync("/api/v1/items/move", moves, StockWireJson.Default.ItemMoves, cancellationToken);
}

/// <summary>IRmsItemImport over the wire: <c>/api/v1/items/rms</c>.</summary>
public sealed class RmsItemImportClient(ServerConnection server) : IRmsItemImport
{
    public Task<IReadOnlyList<RmsMaterialChoice>> ListAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/items/rms", StockWireJson.Default.IReadOnlyListRmsMaterialChoice, cancellationToken);

    public Task<RmsImportResult> ImportAsync(RmsImportRequest request, CancellationToken cancellationToken) =>
        server.PostAsync("/api/v1/items/rms", request, StockWireJson.Default.RmsImportRequest, StockWireJson.Default.RmsImportResult, cancellationToken);
}

/// <summary>IRmsSettingsEditor over the wire: <c>/api/v1/settings/rms</c>.</summary>
public sealed class RmsSettingsEditorClient(ServerConnection server) : IRmsSettingsEditor
{
    public Task<RmsSettingsDetail> GetAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/settings/rms", StockWireJson.Default.RmsSettingsDetail, cancellationToken);

    public Task SaveAsync(RmsSettingsSave settings, CancellationToken cancellationToken) =>
        server.PutAsync("/api/v1/settings/rms", settings, StockWireJson.Default.RmsSettingsSave, cancellationToken);

    public Task<TextResult> TestAsync(CancellationToken cancellationToken) =>
        server.PostAsync("/api/v1/settings/rms/test", new TextResult(string.Empty), StockWireJson.Default.TextResult, StockWireJson.Default.TextResult, cancellationToken);
}
