using System.Reflection;
using TinapayanMMS.UseCases.Status;

namespace TinapayanMMS.Server.Endpoints;

/// <summary><c>GET /status</c>: which app this is and its version, for anyone, with no session (docs/plan/server.md).</summary>
internal static class StatusEndpoints
{
    public static string Version { get; } =
        typeof(StatusEndpoints).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? "0.0.0";

    public static IEndpointRouteBuilder MapStatus(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/status", () => new ServerStatus(ServerStatus.AppName, Version, ServerStatus.CurrentApiVersion));
        return endpoints;
    }
}
