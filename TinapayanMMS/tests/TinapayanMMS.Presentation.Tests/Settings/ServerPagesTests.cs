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

/// <summary>An administrator's pages on the server: Master Reset (docs/adr/0028), Backups and Sign-Ins, over the use cases in process.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ServerPagesTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly ILogger Logger = new LoggerConfiguration().CreateLogger();

    [Test]
    public Task A_master_reset_asks_for_RESET_and_the_password_clears_the_password_each_try_and_says_what_it_did() => UiThread.RunAsync(async () =>
    {
        using var services = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        await UseCase<IUnitOfMeasureEditor>(services).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg")], [], []), Cancellation);
        var announcer = new ResetAnnouncer();
        var state = new MasterResetState(UseCase<IMasterReset>(services), announcer, Logger);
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

    // The server's own answers are the wire tests' (DailyBackupsTests): here, what the tab makes of them.
    [Test]
    public Task The_second_folder_is_set_as_typed_and_stopped_again() => UiThread.RunAsync(async () =>
    {
        using var services = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        var state = new ServerBackupsState(UseCase<IServerSettings>(services), Logger);
        await state.LoadCommand.ExecuteAsync();
        (state.CopyFolder, state.StopCopyingCommand.CanExecute()).Should().Be(("", false));

        state.CopyFolder = @"E:\MMS";
        await state.LoadCommand.ExecuteAsync();
        state.CopyFolder.Should().Be(@"E:\MMS", "what's being typed stays as the server's news comes in");
        await state.SaveCopyFolderCommand.ExecuteAsync();
        state.ErrorMessage.Should().BeNull();
        state.SuccessMessage.Should().Contain(@"copied to E:\MMS");
        state.StopCopyingCommand.CanExecute().Should().BeTrue();

        await state.StopCopyingCommand.ExecuteAsync();
        state.CopyFolder.Should().BeEmpty();
        state.SuccessMessage.Should().Contain("still there");
    });

    [Test]
    public Task The_sign_in_hours_are_saved_and_whats_being_typed_stays_as_the_servers_news_comes_in() => UiThread.RunAsync(async () =>
    {
        using var services = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        var state = new ServerSessionsState(UseCase<IServerSettings>(services), new Link(), Logger);
        await state.LoadCommand.ExecuteAsync();
        state.SaveCommand.CanExecute().Should().BeFalse();

        state.SessionHours = 9;
        await state.LoadCommand.ExecuteAsync();
        state.SessionHours.Should().Be(9);
        await state.SaveCommand.ExecuteAsync();

        (state.ErrorMessage, state.HasUnsavedChanges).Should().Be((null, false));
        (await UseCase<IServerSettings>(services).GetSecurityAsync(Cancellation)).SessionHours.Should().Be(9);
    });

    private sealed class Link : IServerLink
    {
        public string ServerName => "localhost";

        public string Address => "https://localhost:5292";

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
