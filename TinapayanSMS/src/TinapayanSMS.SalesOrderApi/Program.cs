using System.Globalization;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;
using Serilog;
using TinapayanSMS.Infrastructure;
using TinapayanSMS.SalesOrderApi;

// The host the app's database comes from (DatabaseHost), so every repository is registered as the screens' are, with the
// Sales Order API's web server on top. Its database connection is read-only (ReadOnlyConnection), so PostgreSQL itself
// refuses a write. Run as a Windows service (SalesOrderApiService), its settings and its log are in
// %ProgramData%\TinapayanSMS\SalesOrderApi; run from source, it logs to a file beside it. As TinapayanRMS's Recipe API.
var asService = WindowsServiceHelpers.IsWindowsService();
Log.Logger = new LoggerConfiguration()
    .WriteTo.File(
        Path.Combine(SalesOrderApiService.LogFolder(asService), "tinapayansms-salesorderapi-.log"),
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 31,
        formatProvider: CultureInfo.InvariantCulture)
    .CreateLogger();

try
{
    var host = DatabaseHost.CreateBuilder().AddSalesOrderApi();
    if (asService)
    {
        host = host.AsWindowsService();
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
