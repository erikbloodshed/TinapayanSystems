using AwesomeAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using TinapayanSMS.Infrastructure;

namespace TinapayanSMS.SalesOrderApi.Tests.Hosting;

/// <summary>
/// The settings the Sales Order API runs with as setup's service (SalesOrderApiService), read from a folder of the test's own in
/// place of %ProgramData%\TinapayanSMS\SalesOrderApi: the host is built as Program builds it, never started, so no database is
/// reached.
/// </summary>
public class SalesOrderApiServiceTests
{
    [Test]
    public async Task Its_settings_go_over_the_ones_beside_it_and_it_signs_in_with_its_own_password_file()
    {
        using var folder = new ScratchFolder();
        await File.WriteAllTextAsync(
            Path.Combine(folder.Path, SalesOrderApiService.SettingsFileName),
            """{ "SalesOrderApi": { "Key": "the-service-key" }, "Database": { "ReadOnlyUser": "tinapayansms_reader" } }""");

        using var host = Build(folder.Path);

        var settings = host.Services.GetRequiredService<IConfiguration>();
        settings["SalesOrderApi:Key"].Should().Be("the-service-key");
        var connection = new NpgsqlConnectionStringBuilder(settings.GetConnectionString("Default"));
        connection.Username.Should().Be("tinapayansms_reader");
        connection.Passfile.Should().Be(Path.Combine(folder.Path, SalesOrderApiService.PasswordFileName));
        connection.Options.Should().Be("-c default_transaction_read_only=on");
    }

    [Test]
    public void Before_its_setup_it_has_no_key_and_still_signs_in_with_its_own_password_file()
    {
        using var folder = new ScratchFolder();

        using var host = Build(folder.Path);

        var settings = host.Services.GetRequiredService<IConfiguration>();
        settings["SalesOrderApi:Key"].Should().BeEmpty("the one beside it is blank, so it answers only its own computer");
        var connection = new NpgsqlConnectionStringBuilder(settings.GetConnectionString("Default"));
        connection.Username.Should().Be("tinapayansms", "the application's own role, read-only");
        connection.Passfile.Should().Be(Path.Combine(folder.Path, SalesOrderApiService.PasswordFileName));
    }

    [Test]
    public void Its_log_is_in_its_data_folder_as_the_service_and_beside_it_otherwise()
    {
        SalesOrderApiService.LogFolder(asService: true).Should().Be(Path.Combine(SalesOrderApiService.DataFolder, "logs"));
        SalesOrderApiService.LogFolder(asService: false).Should().Be(Path.Combine(AppContext.BaseDirectory, "logs"));
        SalesOrderApiService.DataFolder.Should().Be(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "TinapayanSMS", "SalesOrderApi"));
        SalesOrderApiService.LogFolder(asService: true, @"C:\ProgramData\TinapayanSMS-Test\SalesOrderApi").Should().Be(@"C:\ProgramData\TinapayanSMS-Test\SalesOrderApi\logs");
    }

    [Test]
    public void A_test_copys_service_is_told_its_own_data_folder_and_the_live_one_is_told_none()
    {
        SalesOrderApiService.DataFolderFrom(["--data-folder", @"C:\ProgramData\TinapayanSMS-Test\SalesOrderApi"]).Should().Be(@"C:\ProgramData\TinapayanSMS-Test\SalesOrderApi");
        SalesOrderApiService.DataFolderFrom([]).Should().Be(SalesOrderApiService.DataFolder);
        SalesOrderApiService.DataFolderFrom(["--data-folder"]).Should().Be(SalesOrderApiService.DataFolder, "a switch with nothing after it names no folder");
    }

    /// <summary>The host as Program builds it for the service, with <paramref name="dataFolder"/> as its data folder.</summary>
    private static IHost Build(string dataFolder) =>
        DatabaseHost.CreateBuilder()
            .AddSalesOrderApi(web => web.UseTestServer())
            .AsWindowsService(dataFolder)
            .ConfigureAppConfiguration(ReadOnlyConnection.Apply)
            .Build();

    private sealed class ScratchFolder : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("tinapayansms-salesorderapi-").FullName;

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
