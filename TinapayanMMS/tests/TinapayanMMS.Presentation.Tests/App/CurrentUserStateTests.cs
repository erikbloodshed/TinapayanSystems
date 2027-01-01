using AwesomeAssertions;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Presentation.Tests.App;

/// <summary>Where a user's new forms start: their own default location, else the business's, else the first active one.</summary>
public class CurrentUserStateTests
{
    private static readonly LocationDetail Warehouse = new(1, "Warehouse", true, [], IsDefault: true);
    private static readonly LocationDetail Chiller = new(2, "Chiller", true, []);
    private static readonly LocationDetail OldRoom = new(3, "Old Room", false, []);

    [Test]
    [Arguments(2, "Chiller")]
    [Arguments(null, "Warehouse")]
    [Arguments(3, "Warehouse")]
    [Arguments(9, "Warehouse")]
    public void A_users_own_active_default_comes_first_then_the_business_default(int? own, string expected)
    {
        var user = new CurrentUserState();
        user.Set(new SignedInUser(5, "ben", "Ben", false, [], own));

        user.StartingLocation([Warehouse, Chiller, OldRoom])!.Name.Should().Be(expected);
    }

    [Test]
    public void With_no_default_active_the_first_active_location_is_where_forms_start()
    {
        var user = new CurrentUserState();

        user.StartingLocation([OldRoom, Warehouse with { IsActive = false }, Chiller])!.Name.Should().Be("Chiller");
        user.StartingLocation([OldRoom]).Should().BeNull();
    }
}
