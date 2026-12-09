using TinapayanMMS.Client.Connection;
using TinapayanMMS.UseCases.QuickFind;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.Client.QuickFind;

/// <summary>IQuickFindQueries over the wire: <c>/api/v1/find</c>.</summary>
public sealed class QuickFindQueriesClient(ServerConnection server) : IQuickFindQueries
{
    public Task<IReadOnlyList<FoundRecord>> ReadAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/find", FindWireJson.Default.IReadOnlyListFoundRecord, cancellationToken);
}
