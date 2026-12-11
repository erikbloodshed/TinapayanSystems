using System.Text;
using TinapayanRMS.Setup.Core.Transactions;

namespace TinapayanRMS.Setup.Tests.Transactions;

/// <summary>
/// A PC in a temporary folder for the transaction's tests: TinapayanRMS installed in its Program Files, a new version to
/// put in its place, and setup's journal and rollback folder in its ProgramData. What's on it (every folder and file, and
/// what each file holds) is compared before and after, setup's own folder aside.
/// </summary>
internal sealed class InstallWorld : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "tinapayanrms-setup-tests", Guid.NewGuid().ToString("N"));

    public InstallWorld()
    {
        Write(Pc, @"Program Files\TinapayanRMS\TinapayanRMS.Maui.exe", "old app");
        Write(Pc, @"Program Files\TinapayanRMS\RecipeApi\TinapayanRMS.RecipeApi.exe", "old recipe api");
        Write(Pc, @"Program Files\TinapayanRMS\installation.ini", "[Database]\nName=tinapayanrms\n");
        Write(Source, "TinapayanRMS.Maui.exe", "new app");
        Write(Source, @"RecipeApi\TinapayanRMS.RecipeApi.exe", "new recipe api");
        Write(Source, @"RecipeApi\appsettings.json", "{}");
        Write(Source, @"Scripts\Undo-Update.ps1", "# new script");

        // Setup's own folder is there before its transaction starts: its log is.
        Directory.CreateDirectory(SetupFolder);
    }

    /// <summary>The PC's drive.</summary>
    public string Pc => Path.Combine(root, "pc");

    /// <summary>The new version's files, as setup's payload would give them.</summary>
    public string Source => Path.Combine(root, "source");

    public string Installed => Path.Combine(Pc, @"Program Files\TinapayanRMS");

    public string SetupFolder => Path.Combine(Pc, @"ProgramData\TinapayanRMS\Setup");

    public string JournalFile => Path.Combine(SetupFolder, "journal.jsonl");

    public string RollbackFolder => Path.Combine(SetupFolder, "Rollback");

    /// <summary>An install of the new version: staged, swapped in, its settings written, and a file of its own made.</summary>
    public IReadOnlyList<ITransactionStep> Update(IFileSource? source = null) =>
    [
        new StageFilesStep(source ?? new FolderSource(Source), Installed + ".new", "Unpacking TinapayanRMS"),
        new SwapFolderStep(Installed, Installed + ".new", Installed + ".rollback", "Putting TinapayanRMS in place"),
        new WriteFileStep(Path.Combine(Installed, "installation.ini"), Encoding.UTF8.GetBytes("[Database]\nName=bakeshop\n"), "Its settings"),
        new WriteFileStep(Path.Combine(Pc, @"ProgramData\TinapayanRMS\RecipeApi\recipeapi.json"), Encoding.UTF8.GetBytes("{\"new\":true}"), "The Recipe API's settings"),
    ];

    /// <summary>An uninstall: the installed folder set aside, dropped once it's done.</summary>
    public IReadOnlyList<ITransactionStep> Uninstall() =>
        [new RemoveFolderStep(Installed, Installed + ".rollback", "Removing TinapayanRMS")];

    public TransactionRunner Runner(IFaults? faults = null) =>
        new(new TransactionContext(RollbackFolder, faults) { RetryDelays = [] }, JournalFile);

    /// <summary>The version before, set aside by an install that was done but whose cleanup failed.</summary>
    public void LeaveVersionAside(string text) => Write(Pc, @"Program Files\TinapayanRMS.rollback\TinapayanRMS.Maui.exe", text);

    /// <summary>Every folder and file on the PC, with what each file holds, setup's own folder aside.</summary>
    public IReadOnlyDictionary<string, string> Snapshot()
    {
        var found = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in Directory.EnumerateFileSystemEntries(Pc, "*", SearchOption.AllDirectories))
        {
            if (entry.StartsWith(SetupFolder, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var relative = Path.GetRelativePath(Pc, entry);
            found[relative] = File.Exists(entry) ? File.ReadAllText(entry) : "(folder)";
        }

        return found;
    }

    /// <summary>Setup has nothing left to finish: no journal, no rollback folder.</summary>
    public bool SetupLeftNothing => !File.Exists(JournalFile) && !Directory.Exists(RollbackFolder);

    private static void Write(string folder, string relative, string text)
    {
        var path = Path.Combine(folder, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    public void Dispose()
    {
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
