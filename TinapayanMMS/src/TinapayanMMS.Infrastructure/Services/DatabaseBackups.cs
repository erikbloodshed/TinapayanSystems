using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tinapayan.Shared.Postgres;
using TinapayanMMS.ApplicationCore.Interfaces;

namespace TinapayanMMS.Infrastructure.Services;

/// <inheritdoc cref="IServerBackups"/>
public sealed class DatabaseBackups : IServerBackups
{
    private const string Extension = ".backup";
    private const string StampFormat = "yyyyMMdd_HHmmss";

    private readonly IDbContextFactory<TinapayanMMSDbContext> _dbContextFactory;
    private readonly PostgresTools _tools;
    private readonly TimeProvider _clock;

    public DatabaseBackups(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory, string folder, string? toolsFolder, TimeProvider? clock = null)
    {
        _dbContextFactory = dbContextFactory;
        Folder = folder;
        _tools = new PostgresTools("TinapayanMMS backups", toolsFolder, settingsFile: "server.json");
        _clock = clock ?? TimeProvider.System;
    }

    public string Folder { get; }

    public async Task<string> BackUpAsync(string reason, CancellationToken cancellationToken)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        var connection = new NpgsqlConnectionStringBuilder(dbContext.Database.GetConnectionString());
        Directory.CreateDirectory(Folder);
        var taken = _clock.GetLocalNow().DateTime.ToString(StampFormat, CultureInfo.InvariantCulture);
        var path = Path.Combine(Folder, $"{connection.Database}_{taken}_{reason}{Extension}");
        string[] section = await DatabaseSections.IsSetUpAsync(connection.ConnectionString, cancellationToken)
            ? ["--schema", DatabaseSections.Of(connection.ConnectionString)!]
            : [];
        await _tools.RunAsync("pg_dump", connection, ["--format=custom", .. section, $"--file={path}", connection.Database!], cancellationToken);
        return path;
    }

    public IReadOnlyList<BackupFile> List()
    {
        if (!Directory.Exists(Folder))
        {
            return [];
        }

        return [.. new DirectoryInfo(Folder).EnumerateFiles("*" + Extension)
            .Select(file => new BackupFile(file.Name, file.LastWriteTime, file.Length))
            .OrderByDescending(file => file.TakenAt)];
    }
}
