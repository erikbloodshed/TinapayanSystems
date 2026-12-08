using AwesomeAssertions;
using TinapayanMMS.Client.Changes;
using TinapayanMMS.Server.Tests.Fixtures;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Changes;

namespace TinapayanMMS.Server.Tests.Changes;

/// <summary>
/// Live changes (docs/adr/0005): a change one PC saves reaches every other signed-in PC's line, as its kind and id, and no
/// line opens without a session.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class LiveChangesTests(DatabaseFixture fixture) : WireTestBase(fixture)
{
    private static async Task WaitUntilAsync(Func<bool> condition, string what)
    {
        for (var waited = TimeSpan.Zero; waited < TimeSpan.FromSeconds(20); waited += TimeSpan.FromMilliseconds(50))
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(50);
        }

        throw new TimeoutException($"Still waiting for {what}.");
    }

    [Test]
    public async Task A_user_saved_on_one_pc_is_heard_of_on_another()
    {
        await SeedUserAsync("admin", isAdministrator: true);
        await SeedUserAsync("sup", isAdministrator: true);
        using var office = NewPc();
        using var store = NewPc();
        var heard = new List<(ChangeArea Area, long Id)>();
        var line = On<ChangeFeedClient>(store);
        line.Changed += (area, id) =>
        {
            lock (heard)
            {
                heard.Add((area, id));
            }
        };

        await On<ISignIn>(store).SignInAsync(new SignInRequest("sup", TestPassword, "STORE"), Cancellation);
        await WaitUntilAsync(() => line.IsConnected, "the store's line to open");
        await On<ISignIn>(office).SignInAsync(new SignInRequest("admin", TestPassword, "OFFICE"), Cancellation);
        var id = await On<IUserEditor>(office).SaveAsync(new UserSaveRequest(0, "clerk", "Clerk", false, true, [], TestPassword, null), Cancellation);

        await WaitUntilAsync(() => { lock (heard) { return heard.Contains((ChangeArea.Users, id)); } }, "the change to reach the store");
    }

    [Test]
    public async Task No_line_opens_without_a_session()
    {
        using var pc = NewPc();
        var line = On<ChangeFeedClient>(pc);

        await Task.Delay(500);

        line.IsConnected.Should().BeFalse("nobody has signed in");
    }
}
