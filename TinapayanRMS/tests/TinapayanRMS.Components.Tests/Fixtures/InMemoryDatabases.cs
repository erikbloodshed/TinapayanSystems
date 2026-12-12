using Tinapayan.Shared.Core.Interfaces;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.UseCases.Database;

namespace TinapayanRMS.Components.Tests.Fixtures;

/// <summary>
/// The app's databases for a component test, with no server: tinapayanrms installed and open unless a test says
/// otherwise, the others it adds, and what's chosen remembered.
/// </summary>
public sealed class InMemoryDatabases : IDatabaseLibrary
{
    public List<string> Names { get; } = ["tinapayanrms"];

    public List<string> Chosen { get; } = [];

    public string InstalledName { get; set; } = "tinapayanrms";

    public string OpenName { get; set; } = "tinapayanrms";

    public Task<IReadOnlyList<string>> ListNamesAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<string>>([.. Names]);

    public Task<IReadOnlyList<AppDatabase>> ListAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AppDatabase>>([.. Names.Select(name => new AppDatabase(name, 8 * 1024 * 1024))]);

    public Task<string> CreateEmptyAsync(string? typedName, CancellationToken cancellationToken)
    {
        var name = DatabaseNameRules.NewName(typedName, Names);
        Names.Add(name);
        return Task.FromResult(name);
    }

    public Task<string> CreateFromBackupAsync(DatabaseBackup backup, string? typedName, CancellationToken cancellationToken) =>
        CreateEmptyAsync(typedName, cancellationToken);

    public void Choose(string name) => Chosen.Add(name);
}
