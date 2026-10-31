using System.Text.Json;
using TinapayanPreweigh.ApplicationCore.Interfaces;
using TinapayanPreweigh.ApplicationCore.Rms;

namespace TinapayanPreweigh.Infrastructure.Services;

/// <summary>
/// The settings in a JSON file of this Windows user's own on this PC, %LocalAppData%\TinapayanPreweigh\settings.json by
/// default: each PC reaches the RMS PC by its own address. A file that's missing or can't be read gives the defaults.
/// </summary>
public sealed class JsonSettingsStore(string folder) : ISettingsStore
{
    public static string DefaultFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TinapayanPreweigh");

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private string FilePath => Path.Combine(folder, "settings.json");

    public RmsSettings LoadRms()
    {
        try
        {
            return File.Exists(FilePath) && JsonSerializer.Deserialize<SettingsFile>(File.ReadAllText(FilePath), Options)?.Rms is { } rms
                ? rms
                : RmsSettings.Default;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return RmsSettings.Default;
        }
    }

    public void SaveRms(RmsSettings settings)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(new SettingsFile(settings), Options));
    }

    private sealed record SettingsFile(RmsSettings? Rms);
}
