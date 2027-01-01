using TinapayanRMS.ApplicationCore.Interfaces;

namespace TinapayanRMS.Infrastructure;

/// <summary>
/// The user's choice of database, kept as [Database] Name= in an .ini of the Windows user's own, one for each copy of the
/// app on the disk (MauiProgram.DatabaseChoiceFile), which DatabaseChoiceSettings.AddDatabaseChoice reads as the app starts.
/// Choosing the installed database deletes the file, so the app follows the installed one again, whatever the MSI names
/// next.
/// </summary>
/// <param name="path">The file; null where the app keeps no choice (the tests' and the benchmarks' services), which refuses one.</param>
public sealed class DatabaseChoiceFile(string? path, string installed, string open) : IDatabaseChoice
{
    public string Installed => installed;

    public string Open => open;

    public void Choose(string name)
    {
        if (path is null)
        {
            throw new InvalidOperationException("This copy of the application keeps no choice of database.");
        }

        if (string.Equals(name, installed, StringComparison.Ordinal))
        {
            File.Delete(path);
            return;
        }

        // Written whole beside it, then put in its place: a choice cut short leaves the one before.
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var partial = path + ".partial";
        File.WriteAllText(partial, $"[Database]\nName={name}\n");
        File.Move(partial, path, overwrite: true);
    }
}
