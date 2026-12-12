using AwesomeAssertions;
using Tinapayan.Shared.Setup.Transactions;
using Tinapayan.Shared.Setup.Windows;

namespace Tinapayan.Shared.Setup.Tests.Windows;

/// <summary>
/// Setup's copy of itself (docs/adr/0003), which Apps &amp; features and the recovery task run: put back or taken away by
/// a rollback, but left as it is while a setup runs from it (a program can't overwrite or delete its own exe); and
/// taken away once an uninstall is kept.
/// </summary>
public class CachedSetupTests : IDisposable
{
    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    private readonly string root = Path.Combine(Path.GetTempPath(), "tinapayancafe-cached-setup-tests", Guid.NewGuid().ToString("N"));

    private TransactionContext Context() => new(Path.Combine(root, "rollback")) { RetryDelays = [] };

    private string Cached
    {
        get
        {
            var path = Path.Combine(root, "Setup", "1.0.200", "TinapayanCafe-Setup.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            return path;
        }
    }

    [Test]
    public async Task A_copy_a_failed_first_install_made_goes_but_not_while_a_setup_runs_from_it()
    {
        File.WriteAllText(Cached, "setup 1.0.200");
        await using (new FileStream(Cached, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            await new PutBackCachedSetupUndo(Cached, Copy: null).UndoAsync(Context(), Cancellation);
            File.Exists(Cached).Should().BeTrue("the recovery runs from it");
        }

        await new PutBackCachedSetupUndo(Cached, Copy: null).UndoAsync(Context(), Cancellation);
        File.Exists(Cached).Should().BeFalse();
    }

    [Test]
    public async Task A_copy_a_failed_repair_changed_comes_back_as_it_was_but_not_while_a_setup_runs_from_it()
    {
        File.WriteAllText(Cached, "setup 1.0.200, rebuilt");
        var copy = Path.Combine(root, "before.exe");
        File.WriteAllText(copy, "setup 1.0.200, as it was");
        await using (new FileStream(Cached, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            await new PutBackCachedSetupUndo(Cached, copy).UndoAsync(Context(), Cancellation);
        }

        File.ReadAllText(Cached).Should().Be("setup 1.0.200, rebuilt", "Apps & features ran it, and it can't be written while it runs");
        await new PutBackCachedSetupUndo(Cached, copy).UndoAsync(Context(), Cancellation);
        File.ReadAllText(Cached).Should().Be("setup 1.0.200, as it was");
    }

    [Test]
    public async Task An_uninstall_kept_takes_setups_copy_away_with_its_folder()
    {
        File.WriteAllText(Cached, "setup 1.0.200");
        var folder = Path.GetDirectoryName(Cached)!;

        await new RemoveCachedSetupCommit(folder).CommitAsync(Context(), Cancellation);

        Directory.Exists(folder).Should().BeFalse();
        Directory.Exists(Path.Combine(root, "Setup")).Should().BeTrue("setup's logs stay");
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
