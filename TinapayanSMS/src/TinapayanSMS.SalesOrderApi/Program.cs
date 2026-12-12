using System.Globalization;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;
using Serilog;
using TinapayanSMS.Infrastructure;
using TinapayanSMS.SalesOrderApi;

// The host the app starts from too (DatabaseHost), so every repository is registered as the screens' are, with the
// Sales Order API's web server on top. Its database connection is read-only (ReadOnlyConnection), so PostgreSQL itself
// refuses a write. Installed, it's a Windows service (SalesOrderApiService), with its settings and its log in
// %ProgramData%\TinapayanSMS\SalesOrderApi (a test copy's, setup's --test-instance, where --data-folder says); run from
// source, it logs to a file beside it.
var asService = WindowsServiceHelpers.IsWindowsService();
var dataFolder = SalesOrderApiService.DataFolderFrom(args);
Log.Logger = new LoggerConfiguration()
    .WriteTo.File(
        Path.Combine(SalesOrderApiService.LogFolder(asService, dataFolder), "tinapayansms-salesorderapi-.log"),
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 31,
        formatProvider: CultureInfo.InvariantCulture)
    .CreateLogger();

try
{
    var host = DatabaseHost.CreateBuilder().AddSalesOrderApi();
    if (asService)
    {
        host = host.AsWindowsService(dataFolder);
    }

    await host
        .ConfigureAppConfiguration(ReadOnlyConnection.Apply)
        .UseSerilog()
        .Build()
        .RunAsync();
}
catch (Exception ex)
{
    Log.Fatal(ex, "The Sales Order API stopped");
    throw;
}
finally
{
    await Log.CloseAndFlushAsync();
}
