using TinapayanMMS.Server.Changes;
using TinapayanMMS.Server.Sessions;

namespace TinapayanMMS.Server.Endpoints;

/// <summary>Every endpoint of the server's, by who may ask it (docs/adr/0002). A new area's go with the app's own.</summary>
internal static class EndpointMap
{
    public static void MapEndpoints(this IEndpointRouteBuilder server)
    {
        // The app's own, answered only to one of the server's version.
        var own = server.MapGroup(string.Empty).WithMetadata(new ForTheApp());
        own.MapAccounts();
        own.MapServerSettings();
        own.MapReferenceData();
        own.MapItems();
        own.MapStock();
        own.MapPurchasing();
        own.MapMaterialTransfers();
        own.MapStockReturns();
        own.MapStockControl();
        own.MapReports();
        own.MapData();

        // Whoever asks: setup, the business's other apps with their keys, and an app's line for changes, which has it load again.
        server.MapStatus();
        server.MapProduction();
        server.MapPriceList();
        server.MapHub<ChangesHub>(ChangesHub.Path);
    }
}
