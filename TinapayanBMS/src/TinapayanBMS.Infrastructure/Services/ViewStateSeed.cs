using System.Text.Json;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Planning;
using TinapayanBMS.ApplicationCore.Rms;

namespace TinapayanBMS.Infrastructure.Services;

/// <summary>
/// The view state's first values, taken once from the settings file the WPF app kept for the Windows user
/// (%LocalAppData%\TinapayanBMS\settings.json): the Recipe API's address and key, whether the Vim keys were on, and the
/// Plan table as it was left, which the Plan screen opens in a New plan tab the first time it opens (<see cref="KeptPlanTableKey"/>).
/// So a PC that ran the WPF app opens the window with what it had, as TinapayanRMS's ViewStateSeed did when it left WPF.
/// The file itself is left as it was.
/// </summary>
public static class ViewStateSeed
{
    /// <summary>Written once the seed has run, so it runs once, whatever the file held.</summary>
    public const string SeededKey = "seeded-from-settings-json";

    /// <summary>The Plan table the WPF app left, as its JSON (a <see cref="PlanDraft"/>), until the Plan screen has opened it.</summary>
    public const string KeptPlanTableKey = "kept-plan-table";

    /// <summary>The Vim keys' choice, under the key KeyboardState keeps it at ("on" when they're on).</summary>
    public const string VimKeysKey = "vim-keys";

    /// <summary>Where the WPF app kept its settings for this Windows user.</summary>
    public static string LegacySettingsFile { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TinapayanBMS", "settings.json");

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Copies what <paramref name="legacyFile"/> holds into <paramref name="viewState"/>, once: a file that's missing, or
    /// can't be read, leaves the view state as it is, and the window starts as on a new PC.
    /// </summary>
    public static void Seed(IViewStateStore viewState, string legacyFile)
    {
        if (viewState.ReadList(SeededKey) is not null)
        {
            return;
        }

        if (Read(legacyFile) is { } settings)
        {
            settings.Rms?.WriteTo(viewState);
            if (settings.VimKeys)
            {
                viewState.WriteList(VimKeysKey, ["on"]);
            }

            if (settings.Plan is { Lines.Count: > 0 } plan)
            {
                viewState.WriteList(KeptPlanTableKey, [JsonSerializer.Serialize(plan, Options)]);
            }
        }

        viewState.WriteList(SeededKey, ["yes"]);
    }

    /// <summary>The Plan table the WPF app left, or null once the Plan screen has opened it, or when there was none.</summary>
    public static PlanDraft? KeptPlanTable(IViewStateStore viewState)
    {
        try
        {
            return viewState.ReadList(KeptPlanTableKey) is [var json, ..] ? JsonSerializer.Deserialize<PlanDraft>(json, Options) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Forgets the WPF app's Plan table, once the Plan screen has it in a tab.</summary>
    public static void ForgetKeptPlanTable(IViewStateStore viewState) => viewState.WriteList(KeptPlanTableKey, []);

    private static LegacySettings? Read(string file)
    {
        try
        {
            return File.Exists(file) ? JsonSerializer.Deserialize<LegacySettings>(File.ReadAllText(file), Options) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>The WPF app's settings.json, as its JsonSettingsStore wrote it.</summary>
    private sealed record LegacySettings(RmsSettings? Rms, PlanDraft? Plan, bool VimKeys = false);
}
