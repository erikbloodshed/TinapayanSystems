using Microsoft.EntityFrameworkCore.Design;

namespace BatchFlow.Infrastructure;

/// <summary>
/// Lets `dotnet ef` create a DbContext at design time without running the WPF host. The connection string here is only
/// for migration authoring; the app itself gets its connection string from BatchFlow.UI's appsettings.json.
/// </summary>
public sealed class BatchFlowDbContextFactory : IDesignTimeDbContextFactory<BatchFlowDbContext>
{
    /// <summary>The dev database. No password: Npgsql reads it from the password file (%APPDATA%\postgresql\pgpass.conf).</summary>
    public const string DevelopmentConnectionString = "Host=localhost;Database=batchflow;Username=batchflow";

    public BatchFlowDbContext CreateDbContext(string[] args) =>
        new(BatchFlowDbContext.CreateOptions(DevelopmentConnectionString));
}
