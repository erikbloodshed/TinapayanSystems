using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using TinapayanSMS.Infrastructure;

namespace TinapayanSMS.SalesOrderApi;

/// <summary>
/// The Sales Order API as the Windows service setup installs (the repository's docs/adr/0003), on the PC that holds the
/// database. It runs as its own virtual account, NT SERVICE\TinapayanSMSSalesOrderApi, so nothing in a Windows user's profile
/// is its: what it knows of this PC is in <see cref="DataFolder"/>, which setup fills and locks to the administrators and
/// the service. Its settings there go over the ones beside it, and its connection takes its password from the password file
/// there. Under dotnet run and in the tests it isn't a service, and none of this applies.
/// </summary>
public static class SalesOrderApiService
{
    /// <summary>The service's name, as setup installs it and the scripts find it.</summary>
    public const string Name = "TinapayanSMSSalesOrderApi";

    /// <summary>The settings file's name, beside the API and in <see cref="DataFolder"/>.</summary>
    public const string SettingsFileName = "salesorderapi.json";

    /// <summary>The password file's name in <see cref="DataFolder"/>, in pgpass.conf's form.</summary>
    public const string PasswordFileName = "pgpass.conf";

    /// <summary>%ProgramData%\TinapayanSMS\SalesOrderApi: the service's key, role, password file and logs.</summary>
    public static string DataFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "TinapayanSMS", "SalesOrderApi");

    /// <summary>The switch that gives a test copy's service a data folder of its own (setup's --test-instance).</summary>
    public const string DataFolderSwitch = "--data-folder";

    /// <summary>The data folder the command line names (<see cref="DataFolderSwitch"/>), or else <see cref="DataFolder"/>, the business's.</summary>
    public static string DataFolderFrom(IReadOnlyList<string> args)
    {
        for (var i = 0; i + 1 < args.Count; i++)
        {
            if (string.Equals(args[i], DataFolderSwitch, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }

        return DataFolder;
    }

    /// <summary>Where the API logs: in its data folder (<see cref="DataFolder"/> by default) as the service, and beside it otherwise.</summary>
    public static string LogFolder(bool asService, string? dataFolder = null) =>
        Path.Combine(asService ? dataFolder ?? DataFolder : AppContext.BaseDirectory, "logs");

    /// <summary>
    /// Runs the host as the service when Windows started it as one (UseWindowsService does nothing otherwise), with the
    /// settings in <paramref name="dataFolder"/> (<see cref="DataFolder"/> by default) over those beside it, and the password
    /// file there for its connection (<see cref="ReadOnlyConnection.PasswordFileKey"/>). Add it before
    /// <see cref="ReadOnlyConnection.Apply"/>, which reads both.
    /// </summary>
    public static IHostBuilder AsWindowsService(this IHostBuilder builder, string? dataFolder = null)
    {
        var folder = dataFolder ?? DataFolder;
        return builder
            .UseWindowsService(options => options.ServiceName = Name)
            .ConfigureAppConfiguration(config =>
            {
                config.AddJsonFile(Path.Combine(folder, SettingsFileName), optional: true, reloadOnChange: false);
                config.AddInMemoryCollection([new(ReadOnlyConnection.PasswordFileKey, Path.Combine(folder, PasswordFileName))]);
            });
    }
}
