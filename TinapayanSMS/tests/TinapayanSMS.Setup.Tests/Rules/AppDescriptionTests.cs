using AwesomeAssertions;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Tinapayan.Shared.Testing.Setup;
using TinapayanSMS.Infrastructure;
using TinapayanSMS.SalesOrderApi;

namespace TinapayanSMS.Setup.Tests.Rules;

/// <summary>What setup says TinapayanSMS is (TinapayanSMSApp) against the app itself, which setup references none of, and the administrator's scripts.</summary>
public class AppDescriptionTests
{
    [Test]
    public Task The_administrators_scripts_are_told_the_same() => AppFile.ShouldSayAsync(TinapayanSMSApp.Description);

    [Test]
    public void Its_role_its_section_and_the_database_it_had_are_the_apps_own()
    {
        var connection = new NpgsqlConnectionStringBuilder(new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json")).Build().GetConnectionString("Default"));

        (TinapayanSMSApp.Description.Role, TinapayanSMSApp.Description.EarlierDatabase).Should().Be((connection.Username!, connection.Database!));
        TinapayanSMSApp.Description.Section.Should().Be(TinapayanSMSDbContext.Section);
    }

    [Test]
    public void Its_APIs_names_are_the_ones_it_runs_under()
    {
        var api = TinapayanSMSApp.Description.Api!;

        (api.ServiceName, api.SettingsFile).Should().Be((SalesOrderApiService.Name, SalesOrderApiService.SettingsFileName));
        SalesOrderApiService.DataFolder.Should().EndWith(Path.Combine(TinapayanSMSApp.Description.Name, api.Folder), "setup and the scripts fill it");
        SalesOrderApiService.DataFolderFrom(["--data-folder", "a test copy's"]).Should().Be("a test copy's", "setup gives a test copy's service its own");
    }
}
