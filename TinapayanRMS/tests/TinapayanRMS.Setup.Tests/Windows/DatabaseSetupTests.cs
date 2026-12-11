using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using TinapayanRMS.Setup.Core;
using TinapayanRMS.Setup.Core.Transactions;
using TinapayanRMS.Setup.Core.Windows;

namespace TinapayanRMS.Setup.Tests.Windows;

/// <summary>
/// What setup sets up for the app and the Recipe API (docs/adr/0023), short of PostgreSQL's roles, which need its postgres
/// password: the app's role's line in the Windows user's pgpass.conf, the database left to the app where the user has
/// none, the app's --update-database as setup reads its ending, and the Recipe API's settings.
/// </summary>
public class DatabaseSetupTests : IDisposable
{
    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    private readonly string root = Path.Combine(Path.GetTempPath(), "tinapayanrms-database-setup-tests", Guid.NewGuid().ToString("N"));

    private string PassFile => Path.Combine(root, "postgresql", "pgpass.conf");

    private TransactionContext Context(IProgramRunner? programs = null)
    {
        var windows = new FakeWindows();
        return new TransactionContext(Path.Combine(root, "rollback")) { RetryDelays = [], Windows = windows.Ports with { Programs = programs ?? new ProcessRunner() } };
    }

    [Test]
    public void The_roles_line_takes_the_place_of_its_old_one_first_and_the_users_other_lines_stay()
    {
        AppRole.IsKnownIn(PassFile).Should().BeFalse("there's no file");
        Directory.CreateDirectory(Path.GetDirectoryName(PassFile)!);
        File.WriteAllText(PassFile, "*:*:*:tinapayanrms:stale\r\nlocalhost:5432:*:tinapayanrms:old\r\nlocalhost:5432:*:postgres:theirs\r\nlocalhost:5433:*:tinapayanrms:another\r\n");

        AppRole.WriteLine(PassFile, "new");

        File.ReadAllLines(PassFile).Should().Equal(
            "localhost:5432:*:tinapayanrms:new", "*:*:*:tinapayanrms:stale", "localhost:5432:*:postgres:theirs", "localhost:5433:*:tinapayanrms:another");
        PgPassRules.PasswordOf(File.ReadAllLines(PassFile), "localhost", 5432, "tinapayanrms_shop", "tinapayanrms")
            .Should().Be("new", "libpq takes the first line that matches, and an older one for any host mustn't win");
        AppRole.IsKnownIn(PassFile).Should().BeTrue();
    }

    [Test]
    public void PostgreSQL_is_set_up_for_the_user_signed_in_not_the_administrator_whose_password_Windows_took()
    {
        var clerk = new System.Security.Principal.SecurityIdentifier("S-1-5-21-1-2-3-1001");
        var admin = new System.Security.Principal.SecurityIdentifier("S-1-5-21-1-2-3-500");
        const string own = @"C:\Users\admin\AppData\Roaming\postgresql\pgpass.conf";
        string? Profiles(System.Security.Principal.SecurityIdentifier user) => user.Equals(clerk) ? @"C:\Users\clerk" : null;

        SignedInUser.PassFileFor(clerk, admin, own, Profiles).Should().Be(@"C:\Users\clerk\AppData\Roaming\postgresql\pgpass.conf");
        SignedInUser.PassFileFor(admin, admin, own, Profiles).Should().Be(own, "setup runs as the user signed in");
        SignedInUser.PassFileFor(null, admin, own, Profiles).Should().Be(own, "nobody's signed in: the recovery task, a remote tool");
        SignedInUser.PassFileFor(new("S-1-5-21-1-2-3-1002"), admin, own, Profiles).Should().Be(own, "a user whose profile Windows doesn't list");
    }

    [Test]
    public async Task The_Recipe_API_answering_that_its_database_is_behind_is_the_check_only_where_the_database_was_left_to_the_app()
    {
        var test = InstallIdentity.ForTest("Check");
        var windows = new FakeWindows();
        windows.Services.Add(StepFactory.Service(test), ServiceState.Running);
        var context = new TransactionContext(Path.Combine(root, "rollback")) { RetryDelays = [], Windows = windows.Ports };
        using var listener = new System.Net.HttpListener { Prefixes = { $"http://localhost:{test.Port}/" } };
        listener.Start();
        _ = Task.Run(async () =>
        {
            try
            {
                while (listener.IsListening)
                {
                    var call = await listener.GetContextAsync();
                    call.Response.StatusCode = 503;
                    await call.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes("""{"error":"TinapayanRMS's database is out of date: open the app"}"""));
                    call.Response.Close();
                }
            }
            catch (Exception stopped) when (stopped is System.Net.HttpListenerException or ObjectDisposedException)
            {
                // The test stopped the listener.
            }
        }, Cancellation);

        await new CheckRecipeApiStep(test, "1.0.200", () => true, "Checking") { WaitFor = TimeSpan.FromSeconds(10) }.RunAsync(context, null, Cancellation);

        var waited = () => new CheckRecipeApiStep(test, "1.0.200", () => false, "Checking") { WaitFor = TimeSpan.FromSeconds(1) }.RunAsync(context, null, Cancellation);
        (await waited.Should().ThrowAsync<TimeoutException>()).WithMessage("*503, TinapayanRMS's database is out of date*");
        listener.Stop();
    }

    [Test]
    public async Task A_step_on_the_database_is_left_to_the_app_where_the_user_has_no_password_for_its_role()
    {
        var copy = new RecordingStep();
        var step = new AsAppRoleStep(copy, PassFile);
        var said = new List<string>();

        (await step.CaptureAsync(Context(), Cancellation)).Undo.Should().BeEmpty();
        await step.RunAsync(Context(), new Recorded(said), Cancellation);

        step.Skipped.Should().BeTrue();
        copy.Ran.Should().BeFalse();
        said.Should().ContainSingle().Which.Should().Contain("left to the app");

        AppRole.WriteLine(PassFile, "known");
        await step.CaptureAsync(Context(), Cancellation);
        await step.RunAsync(Context(), null, Cancellation);
        step.Skipped.Should().BeFalse();
        copy.Ran.Should().BeTrue();
    }

    [Test]
    public async Task The_apps_update_runs_on_the_installed_database_as_the_user_and_its_ending_is_read_as_it_means()
    {
        var programs = new FakePrograms();
        var staged = Path.Combine(root, "TinapayanRMS.new");

        await new UpdateDatabaseStep(staged, "tinapayanrms_shop", PassFile, "Updating").RunAsync(Context(programs), null, Cancellation);
        programs.Ran.Should().Be($"{staged}\\TinapayanRMS.Maui.exe --update-database");
        programs.Environment.Should().BeEquivalentTo(new Dictionary<string, string>
        {
            ["ConnectionStrings__Default"] = "Host=localhost;Database=tinapayanrms_shop;Username=tinapayanrms",
            ["PGPASSFILE"] = PassFile,
        });

        programs.Result = new ProgramResult(3, "tinapayanrms_shop is behind, but the backups folder is kept for another Windows user", "");
        var leftToApp = new UpdateDatabaseStep(staged, "tinapayanrms_shop", PassFile, "Updating");
        await leftToApp.RunAsync(Context(programs), null, Cancellation);
        leftToApp.LeftToApp.Should().BeTrue("nothing changed, and the app updates it as it next opens");

        programs.Result = new ProgramResult(1, "", "This database was updated by a newer version of TinapayanRMS.");
        var refused = () => new UpdateDatabaseStep(staged, "tinapayanrms_shop", PassFile, "Updating").RunAsync(Context(programs), null, Cancellation);
        (await refused.Should().ThrowAsync<InvalidOperationException>()).WithMessage("*won't update tinapayanrms_shop: This database was updated by a newer version*");

        programs.Result = new ProgramResult(2, "", "tinapayanrms_shop couldn't be brought up to this version: pg_dump wasn't found");
        var failed = () => new UpdateDatabaseStep(staged, "tinapayanrms_shop", PassFile, "Updating").RunAsync(Context(programs), null, Cancellation);
        (await failed.Should().ThrowAsync<InvalidOperationException>()).WithMessage("*pg_dump wasn't found");
    }

    [Test]
    public void The_Recipe_APIs_settings_keep_its_key_and_what_else_they_hold_and_name_the_role_it_reads_as()
    {
        var folder = Path.Combine(root, "RecipeApi");
        Directory.CreateDirectory(folder);
        RecipeApiSettings.IsConfigured(folder).Should().BeFalse();

        var made = JsonDocument.Parse(RecipeApiSettings.Json(folder, InstallIdentity.Shop, "newkey", out var keyMade)).RootElement;
        keyMade.Should().BeTrue();
        made.GetProperty("RecipeApi").GetProperty("Key").GetString().Should().Be("newkey");
        made.GetProperty("Database").GetProperty("ReadOnlyUser").GetString().Should().Be("tinapayanrms_reader");
        made.TryGetProperty("Kestrel", out _).Should().BeFalse("the shop's port is the one beside the Recipe API");

        File.WriteAllText(Path.Combine(folder, "recipeapi.json"), """{ "RecipeApi": { "Key": "kept" }, "Serilog": { "Level": "Debug" } }""");
        var kept = JsonDocument.Parse(RecipeApiSettings.Json(folder, InstallIdentity.ForTest("Test"), "newkey", out keyMade)).RootElement;
        keyMade.Should().BeFalse("the shop's other apps have the key it had");
        kept.GetProperty("RecipeApi").GetProperty("Key").GetString().Should().Be("kept");
        kept.GetProperty("Serilog").GetProperty("Level").GetString().Should().Be("Debug");
        kept.GetProperty("Kestrel").GetProperty("Endpoints").GetProperty("Http").GetProperty("Url").GetString().Should().Be("http://*:5297");
        kept.GetProperty("Database").GetProperty("ReadOnlyUser").GetString().Should().Be("tinapayanrms_reader_test", "a test copy's own, so the shop's Recipe API keeps its password");

        File.WriteAllBytes(Path.Combine(folder, "recipeapi.json"), RecipeApiSettings.Json(folder, InstallIdentity.Shop, "newkey", out _));
        RecipeApiSettings.IsConfigured(folder).Should().BeFalse("its pgpass.conf has no password for its role");
        File.WriteAllText(Path.Combine(folder, "pgpass.conf"), "localhost:5432:*:tinapayanrms_reader:secret\n");
        RecipeApiSettings.IsConfigured(folder).Should().BeTrue();
        RecipeApiSettings.KeyOf(folder).Should().Be("kept");
    }

    [Test]
    public void A_prerequisite_checked_by_its_signature_is_one_the_named_organisation_signed()
    {
        // .NET's own libraries carry Microsoft's Authenticode signature, as WebView2's installers do.
        var signed = typeof(object).Assembly.Location;
        Prerequisites.IsSignedBy(signed, "Microsoft Corporation").Should().BeTrue();
        Prerequisites.IsSignedBy(signed, "EnterpriseDB Corporation").Should().BeFalse("Windows trusts it, but someone else signed it");

        Directory.CreateDirectory(root);
        var unsigned = Path.Combine(root, "MicrosoftEdgeWebview2Setup.exe");
        File.WriteAllBytes(unsigned, Encoding.ASCII.GetBytes("MZ not signed at all"));
        Prerequisites.IsSignedBy(unsigned, "Microsoft Corporation").Should().BeFalse();
    }

    private sealed class RecordingStep : ITransactionStep
    {
        public bool Ran { get; private set; }

        public string Title => "Copying the database aside";

        public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) => Task.FromResult(StepChanges.None);

        public Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
        {
            Ran = true;
            return Task.CompletedTask;
        }
    }

    private sealed class Recorded(List<string> said) : IProgress<string>
    {
        public void Report(string value) => said.Add(value);
    }

    private sealed class FakePrograms : IProgramRunner
    {
        public ProgramResult Result { get; set; } = new(0, "tinapayanrms_shop is up to date: nothing to apply", "");

        public string? Ran { get; private set; }

        public IReadOnlyDictionary<string, string>? Environment { get; private set; }

        public Task<ProgramResult> RunAsync(string program, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string>? environment,
            IProgress<string>? lines, CancellationToken ct)
        {
            Ran = $"{program} {string.Join(' ', arguments)}";
            Environment = environment;
            return Task.FromResult(Result);
        }
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        try
        {
            Directory.Delete(root, recursive: true);
        }
        catch (IOException)
        {
            // A test's leftovers in the temp folder do no harm.
        }
    }
}
