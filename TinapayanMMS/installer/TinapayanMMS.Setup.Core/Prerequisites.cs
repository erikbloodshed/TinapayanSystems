using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using TinapayanMMS.Setup.Core.Payloads;
using TinapayanMMS.Setup.Core.Transactions;
using TinapayanMMS.Setup.Core.Windows;

namespace TinapayanMMS.Setup.Core;

/// <summary>A prerequisite as installer/prerequisites.json lists it: where it's downloaded from, and how it's checked.</summary>
public sealed record Prerequisite(string Id, string Name, string? Version, string File, string Url, string? Sha512 = null, string? Sha256 = null, string? Signer = null);

public sealed record PrerequisiteList(IReadOnlyList<Prerequisite> Prerequisites);

/// <summary>How a download is going.</summary>
public sealed record DownloadProgress(long Done, long? Total);

/// <summary>
/// The prerequisites a PC lacks, installed before the transaction and kept whatever happens after (docs/adr/0031):
/// taken from the offline setup, or downloaded into setup's own folder, and checked right before each runs, by its
/// SHA-512 or SHA-256, or, for WebView2's, whose addresses serve the latest, by its Authenticode signature.
/// </summary>
public static partial class Prerequisites
{
    public const string ListName = "prerequisites.json";

    /// <summary>The list setup carries (in its prerequisites part).</summary>
    public static async Task<IReadOnlyList<Prerequisite>> ReadAsync(PayloadReader payload, string workFolder, CancellationToken ct)
    {
        var listed = payload.Manifest.Files.FirstOrDefault(file => file.Part == Payload.Prerequisites && file.Path == ListName)
                     ?? throw new DamagedSetupException("Setup carries no list of its prerequisites: it isn't one Build-Installer made.");
        var path = Path.Combine(workFolder, ListName);
        await payload.ExtractAsync(listed, path, ct).ConfigureAwait(false);
        await using var file = File.OpenRead(path);
        return (await JsonSerializer.DeserializeAsync(file, PrerequisitesJson.Default.PrerequisiteList, ct).ConfigureAwait(false))?.Prerequisites
               ?? throw new DamagedSetupException("Setup's list of its prerequisites is damaged.");
    }

    /// <summary>
    /// The prerequisite's installer, in <paramref name="workFolder"/>: out of the offline setup if it carries it (or, for
    /// WebView2, its whole installer), else downloaded; then checked. A file that isn't what's listed is never run.
    /// </summary>
    public static async Task<string> FetchAsync(IReadOnlyList<Prerequisite> list, string id, PayloadReader payload, string workFolder,
        IProgress<DownloadProgress>? progress, CancellationToken ct)
    {
        var wanted = list.Single(item => item.Id == id);
        var carried = id == SetupPackages.WebView2 && list.FirstOrDefault(item => item.Id == "WebView2Offline") is { } whole && Carried(payload, whole.File) is not null
            ? list.First(item => item.Id == "WebView2Offline")
            : wanted;
        var path = Path.Combine(workFolder, carried.File);
        if (Carried(payload, carried.File) is { } inSetup)
        {
            await payload.ExtractAsync(inSetup, path, ct).ConfigureAwait(false);
        }
        else
        {
            await DownloadAsync(wanted, path, progress, ct).ConfigureAwait(false);
            carried = wanted;
        }

        if (!await IsAsListedAsync(carried, path, ct).ConfigureAwait(false))
        {
            File.Delete(path);
            throw new DamagedSetupException($"{carried.File}, from {carried.Url}, isn't the file setup's list names (its hash or signature): it wasn't run.");
        }

        return path;
    }

    /// <summary>
    /// Runs the prerequisite's installer with nothing to ask: true when it wants Windows restarted. PostgreSQL's gets the
    /// postgres password, kept on the PC first when setup made it (docs/adr/0029), and its port, 5432.
    /// </summary>
    public static async Task<bool> InstallAsync(string id, string installer, InstallChoices choices, WindowsPorts ports, CancellationToken ct)
    {
        IReadOnlyList<string> arguments = id switch
        {
            SetupPackages.WebView2 => ["/silent", "/install"],
            SetupPackages.PostgreSql => PostgresInstallRules.InstallerArgumentList(PostgresPortRules.Default, PostgresPasswordFor(choices)),
            _ => ["/install", "/quiet", "/norestart"],
        };
        var result = await ports.Programs.RunAsync(installer, arguments, null, null, ct).ConfigureAwait(false);
        return result.ExitCode switch
        {
            0 or 1638 => false,
            3010 or 1641 => true,
            _ => throw new InvalidOperationException(id == SetupPackages.PostgreSql
                ? $"PostgreSQL 19 couldn't be installed (its installer ended with {result.ExitCode}). Its log is in %TEMP% (install-postgresql.log)."
                : $"The {SetupPackages.NameOf(id)} couldn't be installed (its installer ended with {result.ExitCode})."),
        };
    }

    // The postgres password PostgreSQL is installed with: the one setup made, kept before it's used; the one typed for
    // the data an uninstall left; or the one kept where it's installed again under a server set up before.
    private static string PostgresPasswordFor(InstallChoices choices)
    {
        if (choices.PasswordSource is PasswordSource.Generate or PasswordSource.AskUnchecked && choices.PostgresPassword is { } password)
        {
            KeptPassword.Write(password);
            return password;
        }

        return PgPassRules.PasswordOf(File.ReadAllLines(MachineReader.KeptPasswordFile), "localhost", PostgresPortRules.Default, "postgres", "postgres")
               ?? throw new InvalidOperationException($"The postgres password isn't in {MachineReader.KeptPasswordFile}, where setup keeps it.");
    }

    private static PayloadFile? Carried(PayloadReader payload, string file) =>
        payload.Manifest.Files.FirstOrDefault(carried => carried.Part == Payload.Prerequisites && carried.Path == file);

    private static async Task DownloadAsync(Prerequisite prerequisite, string path, IProgress<DownloadProgress>? progress, CancellationToken ct)
    {
        using var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        try
        {
            using var response = await client.GetAsync(new Uri(prerequisite.Url), HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength;
            await using var from = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            await using var to = File.Create(path);
            var buffer = new byte[81920];
            long done = 0;
            int read;
            while ((read = await from.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                await to.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                done += read;
                progress?.Report(new DownloadProgress(done, total));
            }
        }
        catch (HttpRequestException failed)
        {
            throw new InvalidOperationException($"{prerequisite.Name} couldn't be downloaded from {prerequisite.Url}: {failed.Message} Check this PC's internet, or use the offline setup.", failed);
        }
    }

    private static async Task<bool> IsAsListedAsync(Prerequisite prerequisite, string path, CancellationToken ct)
    {
        await using var file = File.OpenRead(path);
        if (prerequisite.Sha512 is { } sha512)
        {
            return Convert.ToHexString(await SHA512.HashDataAsync(file, ct).ConfigureAwait(false)).Equals(sha512, StringComparison.OrdinalIgnoreCase);
        }

        if (prerequisite.Sha256 is { } sha256)
        {
            return Convert.ToHexString(await SHA256.HashDataAsync(file, ct).ConfigureAwait(false)).Equals(sha256, StringComparison.OrdinalIgnoreCase);
        }

        return IsSignedAndTrusted(path);
    }

    // Authenticode, as Windows checks it: signed, unchanged since, by a publisher whose certificate chains to one Windows trusts.
    private static unsafe bool IsSignedAndTrusted(string path)
    {
        var genericVerifyV2 = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
        fixed (char* file = path)
        {
            var fileInfo = new WinTrustFileInfo { Size = (uint)sizeof(WinTrustFileInfo), FilePath = (IntPtr)file };
            var data = new WinTrustData
            {
                Size = (uint)sizeof(WinTrustData),
                UiChoice = 2,
                RevocationChecks = 0,
                UnionChoice = 1,
                File = (IntPtr)(&fileInfo),
                StateAction = 0,
            };
            return WinVerifyTrust(new IntPtr(-1), genericVerifyV2, ref data) == 0;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WinTrustFileInfo
    {
        public uint Size;
        public IntPtr FilePath;
        public IntPtr File;
        public IntPtr KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WinTrustData
    {
        public uint Size;
        public IntPtr PolicyCallbackData;
        public IntPtr SipClientData;
        public uint UiChoice;
        public uint RevocationChecks;
        public uint UnionChoice;
        public IntPtr File;
        public uint StateAction;
        public IntPtr StateData;
        public IntPtr UrlReference;
        public uint ProviderFlags;
        public uint UiContext;
        public IntPtr SignatureSettings;
    }

    [LibraryImport("wintrust.dll")]
    private static partial int WinVerifyTrust(IntPtr window, in Guid action, ref WinTrustData data);
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(PrerequisiteList))]
internal sealed partial class PrerequisitesJson : JsonSerializerContext;
