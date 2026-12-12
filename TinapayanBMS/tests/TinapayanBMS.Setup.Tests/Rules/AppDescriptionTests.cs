using AwesomeAssertions;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Tinapayan.Shared.Testing.Setup;
using TinapayanBMS.Infrastructure;

namespace TinapayanBMS.Setup.Tests.Rules;

/// <summary>What setup says TinapayanBMS is (TinapayanBMSApp) against the app itself, which setup references none of, and the administrator's scripts.</summary>
public class AppDescriptionTests
{
    [Test]
    public Task The_administrators_scripts_are_told_the_same() => AppFile.ShouldSayAsync(TinapayanBMSApp.Description);

    [Test]
    public void Its_role_its_section_and_the_database_it_had_are_the_apps_own()
    {
        var connection = new NpgsqlConnectionStringBuilder(new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json")).Build().GetConnectionString("Default"));

        (TinapayanBMSApp.Description.Role, TinapayanBMSApp.Description.EarlierDatabase).Should().Be((connection.Username!, connection.Database!));
        TinapayanBMSApp.Description.Section.Should().Be(TinapayanBMSDbContext.Section);
    }
}
