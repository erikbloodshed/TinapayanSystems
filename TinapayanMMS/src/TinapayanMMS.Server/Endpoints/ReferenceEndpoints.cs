using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Suppliers;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.Server.Endpoints;

/// <summary>Settings' lists (units, categories, locations, departments, Stores) and the suppliers (docs/plan/server.md).</summary>
internal static class ReferenceEndpoints
{
    public static IEndpointRouteBuilder MapReferenceData(this IEndpointRouteBuilder endpoints)
    {
        var settings = endpoints.MapGroup("/api/v1/settings").RequireAuthorization();
        MapTable<IUnitOfMeasureEditor, UnitOfMeasureDetail>(settings, "/units");
        MapTable<ICategoryEditor, CategoryDetail>(settings, "/categories");
        MapTable<ILocationEditor, LocationDetail>(settings, "/locations");
        MapTable<IDepartmentEditor, DepartmentDetail>(settings, "/departments");
        MapTable<ITaxingSchemeEditor, TaxingSchemeDetail>(settings, "/taxing-schemes");
        settings.MapGet("/stores", (IStoresSettingsEditor editor, CancellationToken ct) => editor.GetAsync(ct));
        settings.MapPut("/stores", async (StoresSettingsDetail detail, IStoresSettingsEditor editor, CancellationToken ct) =>
        {
            await editor.SaveAsync(detail, ct);
            return Results.NoContent();
        });
        settings.MapGet("/printing", (IPrintSettingsEditor editor, CancellationToken ct) => editor.GetAsync(ct));
        settings.MapPut("/printing", async (PrintSettingsDetail detail, IPrintSettingsEditor editor, CancellationToken ct) =>
        {
            await editor.SaveAsync(detail, ct);
            return Results.NoContent();
        });

        var suppliers = endpoints.MapGroup("/api/v1/suppliers").RequireAuthorization();
        suppliers.MapGet("/", (ISupplierEditor editor, CancellationToken ct) => editor.ListAsync(ct));
        suppliers.MapGet("/{id:int}/orders", (int id, ISupplierEditor editor, CancellationToken ct) => editor.GetOrdersAsync(id, ct));
        suppliers.MapPost("/", async (SupplierSaveRequest request, ISupplierEditor editor, CancellationToken ct) => new IdResult(await editor.SaveAsync(request, ct)));
        return endpoints;
    }

    private static void MapTable<TEditor, TItem>(RouteGroupBuilder group, string path)
        where TEditor : ILookupTableEditor<TItem>
        where TItem : class
    {
        group.MapGet(path, (TEditor editor, CancellationToken ct) => editor.GetAllAsync(ct));
        group.MapPost(path, async (LookupTableChanges<TItem> changes, TEditor editor, CancellationToken ct) =>
        {
            await editor.SaveAsync(changes, ct);
            return Results.NoContent();
        });
    }
}
