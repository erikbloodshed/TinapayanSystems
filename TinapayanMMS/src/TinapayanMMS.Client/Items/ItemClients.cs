using TinapayanMMS.Client.Connection;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Rms;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.Client.Items;

/// <summary>IItemQueries over the wire: <c>/api/v1/items</c>.</summary>
public sealed class ItemQueriesClient(ServerConnection server) : IItemQueries
{
    public Task<IReadOnlyList<ItemSummary>> ListAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/items", WireJson.Default.IReadOnlyListItemSummary, cancellationToken);

    public Task<ItemDetail> GetAsync(int id, CancellationToken cancellationToken) =>
        server.GetAsync(FormattableString.Invariant($"/api/v1/items/{id}"), WireJson.Default.ItemDetail, cancellationToken);

    public Task<ItemChoices> GetChoicesAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/items/choices", WireJson.Default.ItemChoices, cancellationToken);

    public Task<TextResult> NextCodeAsync(int categoryId, CancellationToken cancellationToken) =>
        server.GetAsync(FormattableString.Invariant($"/api/v1/items/next-code/{categoryId}"), WireJson.Default.TextResult, cancellationToken);

    public Task<IReadOnlyList<SupplierCatalogLine>> GetCatalogAsync(int supplierId, CancellationToken cancellationToken) =>
        server.GetAsync(FormattableString.Invariant($"/api/v1/suppliers/{supplierId}/catalog"), WireJson.Default.IReadOnlyListSupplierCatalogLine, cancellationToken);
}

/// <summary>IItemEditor over the wire: <c>/api/v1/items</c>.</summary>
public sealed class ItemEditorClient(ServerConnection server) : IItemEditor
{
    public async Task<int> SaveAsync(ItemSaveRequest request, CancellationToken cancellationToken) =>
        (int)(await server.PostAsync("/api/v1/items", request, WireJson.Default.ItemSaveRequest, WireJson.Default.IdResult, cancellationToken)).Id;

    public Task RenameAsync(ItemRename rename, CancellationToken cancellationToken) =>
        server.PostAsync("/api/v1/items/rename", rename, WireJson.Default.ItemRename, cancellationToken);

    public Task MoveAsync(ItemMoves moves, CancellationToken cancellationToken) =>
        server.PostAsync("/api/v1/items/move", moves, WireJson.Default.ItemMoves, cancellationToken);
}

/// <summary>IRmsItemImport over the wire: <c>/api/v1/items/rms</c>.</summary>
public sealed class RmsItemImportClient(ServerConnection server) : IRmsItemImport
{
    public Task<IReadOnlyList<RmsMaterialChoice>> ListAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/items/rms", WireJson.Default.IReadOnlyListRmsMaterialChoice, cancellationToken);

    public Task<RmsImportResult> ImportAsync(RmsImportRequest request, CancellationToken cancellationToken) =>
        server.PostAsync("/api/v1/items/rms", request, WireJson.Default.RmsImportRequest, WireJson.Default.RmsImportResult, cancellationToken);
}

/// <summary>IRmsSettingsEditor over the wire: <c>/api/v1/settings/rms</c>.</summary>
public sealed class RmsSettingsEditorClient(ServerConnection server) : IRmsSettingsEditor
{
    public Task<RmsSettingsDetail> GetAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/settings/rms", WireJson.Default.RmsSettingsDetail, cancellationToken);

    public Task SaveAsync(RmsSettingsSave settings, CancellationToken cancellationToken) =>
        server.PutAsync("/api/v1/settings/rms", settings, WireJson.Default.RmsSettingsSave, cancellationToken);

    public Task<TextResult> TestAsync(CancellationToken cancellationToken) =>
        server.PostAsync("/api/v1/settings/rms/test", new TextResult(string.Empty), WireJson.Default.TextResult, WireJson.Default.TextResult, cancellationToken);
}
