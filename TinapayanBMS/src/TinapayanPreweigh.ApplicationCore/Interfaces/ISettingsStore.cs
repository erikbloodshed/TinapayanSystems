using TinapayanPreweigh.ApplicationCore.Planning;
using TinapayanPreweigh.ApplicationCore.Rms;

namespace TinapayanPreweigh.ApplicationCore.Interfaces;

/// <summary>
/// This Windows user's settings on this PC: where TinapayanRMS's Recipe API is, the Plan screen's table as it was left, and
/// whether the Vim keys are on.
/// </summary>
public interface ISettingsStore
{
    /// <summary>The saved settings, or RmsSettings.Default when none were saved, or the file can't be read.</summary>
    RmsSettings LoadRms();

    void SaveRms(RmsSettings settings);

    /// <summary>The Plan screen's table as it was left; null when none was kept, or the file can't be read.</summary>
    PlanDraft? LoadPlanDraft();

    /// <summary>Keeps the Plan screen's table; null forgets it.</summary>
    void SavePlanDraft(PlanDraft? draft);

    /// <summary>Whether the Vim keys were left on (Settings' Keyboard card); off when nothing was saved.</summary>
    bool LoadVimKeys();

    void SaveVimKeys(bool on);
}
