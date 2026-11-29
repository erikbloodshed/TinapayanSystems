using Microsoft.Extensions.Configuration;
using Npgsql;

namespace TinapayanRMS.Infrastructure;

/// <summary>
/// What the MSI's Database page set for this PC, in an installation.ini it writes beside the app and beside the Recipe
/// API (installer/Package.wxs): the database's name, which goes over appsettings.json's. A copy built from source has no
/// such file, so the developer's, the tests' and the MCP server's databases are appsettings.json's as before. Added after
/// appsettings.json and before anything that should outrank it (the app's environment variables).
/// </summary>
public static class InstallationSettings
{
    /// <summary>The file's name, beside each installed program.</summary>
    public const string FileName = "installation.ini";

    /// <summary>The database's name: [Database] Name= in the file.</summary>
    public const string DatabaseNameKey = "Database:Name";

    /// <summary>
    /// Adds <see cref="FileName"/> in <paramref name="folder"/>, when it's there, and puts the database name it holds into
    /// ConnectionStrings:Default, the rest of that connection string as it was.
    /// </summary>
    public static IConfigurationBuilder AddInstallationSettings(this IConfigurationBuilder config, string folder)
    {
        config.AddIniFile(Path.Combine(folder, FileName), optional: true, reloadOnChange: false);

        var settings = config.Build();
        var name = settings[DatabaseNameKey];
        if (!string.IsNullOrWhiteSpace(name))
        {
            var connectionString = settings.GetConnectionString("Default")
                ?? throw new InvalidOperationException("Missing 'ConnectionStrings:Default' configuration value.");
            config.AddInMemoryCollection([new("ConnectionStrings:Default", WithDatabase(connectionString, name))]);
        }

        return config;
    }

    /// <summary><paramref name="connectionString"/> to the database <paramref name="name"/>, quoted as Npgsql needs it.</summary>
    public static string WithDatabase(string connectionString, string name) =>
        new NpgsqlConnectionStringBuilder(connectionString) { Database = name.Trim() }.ConnectionString;
}
