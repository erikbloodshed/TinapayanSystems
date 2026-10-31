using System.Text.Json;
using TinapayanPreweigh.ApplicationCore.Interfaces;
using TinapayanPreweigh.ApplicationCore.Planning;
using TinapayanPreweigh.ApplicationCore.Rms;

namespace TinapayanPreweigh.Infrastructure.Services;

/// <summary>
/// The settings in a JSON file of this Windows user's own on this PC, %LocalAppData%\TinapayanPreweigh\settings.json by
/// default: each PC reaches the RMS PC by its own address and keeps its own Plan table, and each person turns the Vim keys
/// on or off for themselves. A file that's missing or can't be read gives the defaults. Each save keeps what the other
/// parts of the file hold.
/// </summary>
public sealed class JsonSettingsStore(string folder) : ISettingsStore
{
    public static string DefaultFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TinapayanPreweigh");

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private string FilePath => Path.Combine(folder, "settings.json");

    public RmsSettings LoadRms() => Read()?.Rms ?? RmsSettings.Default;

    public void SaveRms(RmsSettings settings) => Write((Read() ?? new SettingsFile(null, null)) with { Rms = settings });

    public PlanDraft? LoadPlanDraft() => Read()?.Plan;

    public void SavePlanDraft(PlanDraft? draft) => Write((Read() ?? new SettingsFile(null, null)) with { Plan = draft });

    public bool LoadVimKeys() => Read()?.VimKeys ?? false;

    public void SaveVimKeys(bool on) => Write((Read() ?? new SettingsFile(null, null)) with { VimKeys = on });

    private SettingsFile? Read()
    {
        try
        {
            return File.Exists(FilePath) ? JsonSerializer.Deserialize<SettingsFile>(File.ReadAllText(FilePath), Options) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private void Write(SettingsFile file)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(file, Options));
    }

    private sealed record SettingsFile(RmsSettings? Rms, PlanDraft? Plan, bool VimKeys = false);
}
