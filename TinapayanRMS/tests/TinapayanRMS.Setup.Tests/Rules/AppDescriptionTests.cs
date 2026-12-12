using AwesomeAssertions;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Tinapayan.Shared.Testing.Setup;
using TinapayanRMS.Infrastructure;
using TinapayanRMS.RecipeApi;

namespace TinapayanRMS.Setup.Tests.Rules;

/// <summary>What setup says TinapayanRMS is (TinapayanRMSApp) against the app itself, which setup references none of, and the administrator's scripts.</summary>
public class AppDescriptionTests
{
    [Test]
    public Task The_administrators_scripts_are_told_the_same() => AppFile.ShouldSayAsync(TinapayanRMSApp.Description);

    [Test]
    public void Its_role_its_section_and_the_database_it_had_are_the_apps_own()
    {
        var connection = new NpgsqlConnectionStringBuilder(new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json")).Build().GetConnectionString("Default"));

        (TinapayanRMSApp.Description.Role, TinapayanRMSApp.Description.EarlierDatabase).Should().Be((connection.Username!, connection.Database!));
        TinapayanRMSApp.Description.Section.Should().Be(TinapayanRMSDbContext.Section);
    }

    [Test]
    public void Its_APIs_names_are_the_ones_it_runs_under()
    {
        var api = TinapayanRMSApp.Description.Api!;

        (api.ServiceName, api.SettingsFile).Should().Be((RecipeApiService.Name, RecipeApiService.SettingsFileName));
        RecipeApiService.DataFolder.Should().EndWith(Path.Combine(TinapayanRMSApp.Description.Name, api.Folder), "setup and the scripts fill it");
        RecipeApiService.DataFolderFrom(["--data-folder", "a test copy's"]).Should().Be("a test copy's", "setup gives a test copy's service its own");
    }
}
