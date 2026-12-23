using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;

namespace TinapayanMMS.ApplicationCore.Tests.Rules;

/// <summary>Which app MMS Server works with (docs/adr/0002): one of its own version, any other told which PC to update.</summary>
public class AppVersionRulesTests
{
    [Test]
    [Arguments("1.0.205", "1.0.205")]
    [Arguments("1.0", "1.0.0")]
    public void An_app_of_the_servers_version_is_let_in_a_development_builds_too(string app, string server)
    {
        var asking = () => AppVersionRules.EnsureSame(app, server);

        asking.Should().NotThrow();
    }

    [Test]
    [Arguments("1.0.99", "1.0.205", "This PC has TinapayanMMS 1.0.99, and MMS Server is 1.0.205. They have to be the same version: run version 1.0.205's setup on this PC.")]
    [Arguments("1.0.205", "1.0.99", "This PC has TinapayanMMS 1.0.205, and MMS Server is 1.0.99. They have to be the same version: run version 1.0.205's setup on the server's PC.")]
    [Arguments("1.0", "1.0.205", "This PC has TinapayanMMS 1.0, and MMS Server is 1.0.205. They have to be the same version: run version 1.0.205's setup on this PC.")]
    [Arguments("next", "1.0.205", "This PC has TinapayanMMS next, and MMS Server is 1.0.205. They have to be the same version: run version 1.0.205's setup on this PC.")]
    [Arguments(null, "1.0.205", "This PC's TinapayanMMS is older than MMS Server, which is 1.0.205. They have to be the same version: run version 1.0.205's setup on this PC.")]
    public void Any_other_is_refused_and_told_which_pc_is_behind(string? app, string server, string told)
    {
        var asking = () => AppVersionRules.EnsureSame(app, server);

        asking.Should().Throw<BusinessRuleException>().WithMessage(told);
    }
}
