using System.Runtime.InteropServices;
using TinapayanMMS.Setup;
using TinapayanMMS.Setup.Core;
using TinapayanMMS.Setup.Core.Payloads;

// The DLLs setup calls into come from System32 alone, never one planted beside a setup run from Downloads.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

Console.OutputEncoding = System.Text.Encoding.UTF8;
var options = SetupOptions.Parse(args, out var problem);
if (problem is not null)
{
    await Console.Error.WriteLineAsync($"{problem}\n\n{SetupOptions.Usage}");
    return 87;
}

if (options.Help)
{
    Console.WriteLine(SetupOptions.Usage);
    return ExitCodes.Success;
}

if (options.Packing)
{
    return Pack(options);
}

// An uninstall Apps & features runs from setup's own copy, which it then takes away: it runs from a copy in the temp folder.
if (options.Uninstall && !options.FromTemp
    && Environment.ProcessPath!.StartsWith(options.Identity.SetupFolder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
{
    return Lifeline.RunFromTemp(args);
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

if (options.FromTemp)
{
    Lifeline.RemoveSelfAfterExit();
}

if (!options.Unattended && Lifeline.OwnsWindow())
{
    Console.WriteLine("\nPress Enter to close.");
    Console.ReadLine();
}

return code;

// --pack (Build-Installer's): this exe, as built, with the folders' files appended, written to --out.
static int Pack(SetupOptions options)
{
    var parts = new List<(string Part, string Folder)>();
    foreach (var (option, part) in new[] { ("--app", Payload.App), ("--server-files", Payload.Server), ("--scripts", Payload.Scripts), ("--prerequisites", Payload.Prerequisites) })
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
