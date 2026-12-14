using System.Reflection;
using System.Runtime.InteropServices;
using Tinapayan.Shared.Core.Interfaces;

namespace TinapayanMMS.UseCases.Status;

/// <summary>
/// Settings' About (the repository's docs/adr/0011-about.md): what the app can't see for itself, as only MMS Server reaches the
/// database (docs/adr/0002). For anyone signed in.
/// </summary>
public interface IServerAbout
{
    Task<ServerAbout> GetAsync(CancellationToken cancellationToken);
}

/// <summary>MMS Server's PC, and the database it keeps.</summary>
/// <param name="Version">The version of the server running, as <c>/status</c> tells it.</param>
/// <param name="DatabaseServer">The PC PostgreSQL is on, and its port.</param>
public sealed record ServerAbout(
    string Version, string Computer, string Windows, string DotNet, string Database, string Section, string DatabaseServer, string PostgresVersion);

/// <inheritdoc cref="IServerAbout"/>
internal sealed class ServerAboutReader(IDatabaseInfo database) : IServerAbout
{
    public async Task<ServerAbout> GetAsync(CancellationToken cancellationToken) => new(
        Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0",
        Environment.MachineName,
        $"{Environment.OSVersion.Version} ({RuntimeInformation.OSArchitecture})",
        Environment.Version.ToString(),
        database.Place.Database,
        database.Place.Section,
        database.Place.Server,
        await database.ReadServerVersionAsync(cancellationToken));
}
