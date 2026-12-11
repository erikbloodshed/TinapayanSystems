using System.Runtime.InteropServices;
using TinapayanRMS.Setup.Core.Transactions;

namespace TinapayanRMS.Setup.Core.Windows;

/// <summary>
/// Setup's copy of itself, which Apps &amp; features runs to change or remove TinapayanRMS and which rolls back an install
/// a power cut stopped: in setup's own folder, for administrators to change and everyone to run. Once the install is
/// kept, the copies of older versions go.
/// </summary>
public sealed class CacheSetupStep(InstallIdentity identity, string version, string setupExe, string title) : ITransactionStep
{
    public const string ExeName = "TinapayanRMS-Setup.exe";

    public string Title => title;

    public static string CachedExe(InstallIdentity identity, string version) => Path.Combine(identity.SetupFolder, version, ExeName);

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct)
    {
        var cached = CachedExe(identity, version);
        var folder = Path.GetDirectoryName(cached)!;
        string? copy = null;
        if (File.Exists(cached))
        {
            copy = context.NewCopyPath(ExeName);
            File.Copy(cached, copy);
        }

        return Task.FromResult(new StepChanges(
            [new DeleteEmptyFolderUndo(folder), new PutBackCachedSetupUndo(cached, copy)],
            [new DeleteOtherCachedSetupsCommit(identity.SetupFolder, version)]));
    }

    public Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        var cached = CachedExe(identity, version);
        if (!string.Equals(Path.GetFullPath(setupExe), Path.GetFullPath(cached), StringComparison.OrdinalIgnoreCase))
        {
            Folders.Protect(Path.GetDirectoryName(cached)!, usersMayRun: true);
            File.Copy(setupExe, cached, overwrite: true);
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// Setup's copy of itself put back as it was, or taken away where there was none; but left as it is while a setup runs
/// from it (Restart Manager names who holds it), as a recovery started from it, or from Apps &amp; features, does: a
/// program can't overwrite or delete its own exe, and a copy of setup left over does no harm (the next install kept
/// takes other versions' away).
/// </summary>
/// <param name="Copy">The copy in the rollback folder; null when there was no copy of setup there.</param>
public sealed record PutBackCachedSetupUndo(string Path, string? Copy) : UndoAction
{
    public override string Describe() => Copy is null ? $"Took away {Path}" : $"Put {Path} back as it was";

    public override Task UndoAsync(TransactionContext context, CancellationToken ct)
    {
        if (File.Exists(Path) && FilesInUse.WhoHolds([Path]).Count > 0)
        {
            return Task.CompletedTask;
        }

        if (Copy is null)
        {
            if (File.Exists(Path))
            {
                File.SetAttributes(Path, FileAttributes.Normal);
                File.Delete(Path);
            }
        }
        else if (File.Exists(Copy))
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            File.Copy(Copy, Path, overwrite: true);
        }

        return Task.CompletedTask;
    }
}

/// <summary>Once the install is kept, the copies of setup's other versions go: only the one installed rolls it back.</summary>
public sealed record DeleteOtherCachedSetupsCommit(string SetupFolder, string Version) : CommitAction
{
    public override string Describe() => "Took away setup's copies of other versions";

    public override Task CommitAsync(TransactionContext context, CancellationToken ct)
    {
        if (Directory.Exists(SetupFolder))
        {
            foreach (var folder in Directory.EnumerateDirectories(SetupFolder).Where(folder => System.Version.TryParse(Path.GetFileName(folder), out _)
                         && !string.Equals(Path.GetFileName(folder), Version, StringComparison.Ordinal)))
            {
                FileOperations.DeleteFolder(folder);
            }
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// An uninstall's last step: setup's copy of itself taken away, but only once the uninstall is kept, as the recovery task
/// runs it until then. Nothing to put back.
/// </summary>
public sealed class RemoveCachedSetupStep(string folder, string title) : ITransactionStep
{
    public string Title => title;

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) =>
        Task.FromResult(new StepChanges([], [new RemoveCachedSetupCommit(folder)]));

    public Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct) => Task.CompletedTask;
}

/// <summary>
/// Setup's copy of itself taken away once an uninstall is kept. What a setup still runs from (the copy Apps &amp; features
/// started, waiting for the uninstall it handed to a copy elsewhere) can't go while it runs: Windows takes it away as
/// it next starts (MoveFileEx, MOVEFILE_DELAY_UNTIL_REBOOT), the folder after it.
/// </summary>
public sealed partial record RemoveCachedSetupCommit(string Folder) : CommitAction
{
    private const uint DelayUntilReboot = 0x4;

    public override string Describe() => $"Took away {Folder}, setup's copy of itself";

    public override Task CommitAsync(TransactionContext context, CancellationToken ct)
    {
        if (!Directory.Exists(Folder))
        {
            return Task.CompletedTask;
        }

        var held = false;
        foreach (var file in Directory.EnumerateFiles(Folder, "*", SearchOption.AllDirectories).ToList())
        {
            try
            {
                File.SetAttributes(file, FileAttributes.Normal);
                File.Delete(file);
            }
            catch (Exception inUse) when (inUse is IOException or UnauthorizedAccessException)
            {
                held = true;
                LaterOrThrow(file);
            }
        }

        if (!held)
        {
            Directory.Delete(Folder, recursive: true);
            return Task.CompletedTask;
        }

        // Deepest first, so each folder is empty by the time Windows comes to it.
        foreach (var folder in Directory.EnumerateDirectories(Folder, "*", SearchOption.AllDirectories).OrderByDescending(path => path.Length).Append(Folder))
        {
            LaterOrThrow(folder);
        }

        return Task.CompletedTask;
    }

    private static void LaterOrThrow(string path)
    {
        if (!MoveFileExW(path, null, DelayUntilReboot))
        {
            throw new IOException($"Couldn't have Windows take away {path} as it next starts (error {Marshal.GetLastPInvokeError()}).");
        }
    }

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool MoveFileExW(string existing, string? replacement, uint flags);
}
