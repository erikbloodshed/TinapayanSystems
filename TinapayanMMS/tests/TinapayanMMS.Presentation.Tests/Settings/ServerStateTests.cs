using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.Settings;
using TinapayanMMS.Presentation.Tests.Fixtures;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Presentation.Tests.Settings;

/// <summary>Settings → Server's Master Reset (ServerState, docs/adr/0028), over the use cases in process.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ServerStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly ILogger Logger = new LoggerConfiguration().CreateLogger();

    [Test]
    public Task A_master_reset_asks_for_RESET_and_the_password_clears_the_password_each_try_and_says_what_it_did() => UiThread.RunAsync(async () =>
    {
        using var services = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        await UseCase<IUnitOfMeasureEditor>(services).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg")], [], []), Cancellation);
        var announcer = new ResetAnnouncer();
        var state = new ServerState(UseCase<IServerSettings>(services), new Link(), UseCase<IMasterReset>(services), announcer, Logger);
        var told = new List<string>();
        announcer.Announced += told.Add;

        (state.ResetWord, state.ResetPassword) = ("RESET", "not it at all");
        await state.ResetCommand.ExecuteAsync();
        (state.ErrorMessage, state.ResetWord, state.ResetPassword).Should().Be(("Your password isn't right.", "RESET", ""));
        (await UseCase<IUnitOfMeasureEditor>(services).GetAllAsync(Cancellation)).Should().ContainSingle("nothing is reset");

        state.ResetPassword = TestPassword;
        await state.ResetCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        (state.ResetWord, state.ResetPassword).Should().Be(("", ""));
        told.Should().Equal("MMS is reset: everything is as on the day it was installed, but your account. How it was before is backed up on the server's PC, as BeforeStartOver.backup.");
        (await UseCase<IUnitOfMeasureEditor>(services).GetAllAsync(Cancellation)).Should().BeEmpty();
    });

    private sealed class Link : IServerLink
    {
        public string ServerName => "localhost";

        public string? TrustedFingerprint => null;

        public event Action? SessionEnded
        {
            add { }
            remove { }
        }

        public void Trust(string fingerprint)
        {
        }
    }
}
