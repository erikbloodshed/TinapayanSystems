using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.RecipeApi.Contracts;

namespace TinapayanRMS.RecipeApi.Endpoints;

/// <summary>
/// The kits a batch's lines are weighed out into, which a mix's and a product's lines name by kitId. Apart from
/// CatalogEndpoints, which is at what CA1506 allows.
/// </summary>
public static class KitEndpoints
{
    public static void Map(RouteGroupBuilder api) =>
        // In their order, as a batch lists them; a line naming none is in the batch's own kit, which comes last.
        api.MapGet("/kits", async (IKitRepository kits, CancellationToken cancellationToken) =>
            (await kits.GetAllAsync(cancellationToken))
                .Select(k => new KitInfo(k.Id, k.Name, k.SortOrder))
                .ToList());
}
