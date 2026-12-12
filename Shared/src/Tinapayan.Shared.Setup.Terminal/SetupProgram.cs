using Tinapayan.Shared.Setup.Payloads;

namespace Tinapayan.Shared.Setup.Terminal;

/// <summary>An app's setup from its command line to its exit code (the repository's docs/adr/0003): the whole of the app's own exe.</summary>
public static class SetupProgram
{
    public static async Task<int> RunAsync(AppDescription app, string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        var options = SetupOptions.Parse(app, args, out var problem);
        if (problem is not null)
        {
            await Console.Error.WriteLineAsync($"{problem}\n\n{SetupOptions.UsageOf(app)}");
            return 87;
        }

        if (options.Help)
        {
            Console.WriteLine(SetupOptions.UsageOf(app));
            return ExitCodes.Success;
        }

        if (options.Packing)
        {
            return Pack(options);
        }

        // An uninstall Apps & features runs from setup's own copy, which it then takes away: it runs from a copy elsewhere.
        if (options.Uninstall && !options.FromCopy
            && Environment.ProcessPath!.StartsWith(options.Identity.SetupFolder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            return Lifeline.RunFromCopy(options.Identity, args);
        }

        int code;
        try
        {
            code = await new SetupRun(options).RunAsync();
        }
        catch (Exception unexpected)
        {
            Terminal.Problem($"Setup stopped: {unexpected.Message}");
            Terminal.Log(unexpected.ToString());
            Terminal.End($"What it did is in {Terminal.LogFile}. Run setup again: it finishes or puts back what this one left.", failed: true);
            code = ExitCodes.Failed;
        }
        finally
        {
            Terminal.CloseLog();
        }

        if (options.FromCopy)
        {
            Lifeline.RemoveSelfAfterExit();
        }

        if (!options.Unattended && Lifeline.OwnsWindow())
        {
            Console.WriteLine("\nPress Enter to close.");
            Console.ReadLine();
        }

        return code;
    }

    // --pack (Build-Installer's): this exe, as built, with the folders' files appended, written to --out.
    private static int Pack(SetupOptions options)
    {
        var parts = new List<(string Part, string Folder)>();
        foreach (var (option, part) in new[] { ("--app", Payload.App), ("--service-files", Payload.Service), ("--scripts", Payload.Scripts), ("--prerequisites", Payload.Prerequisites) })
        {
            if (options.Pack.TryGetValue(option, out var folder) && folder.Length > 0)
            {
                parts.Add((part, folder));
            }
        }

        var manifest = Payload.Write(Environment.ProcessPath!, parts, options.Pack.GetValueOrDefault("--version", "1.0.0"), options.Pack["--out"]);
        Console.WriteLine($"Packed {manifest.Files.Count} files into {options.Pack["--out"]}.");
        return ExitCodes.Success;
    }
}
