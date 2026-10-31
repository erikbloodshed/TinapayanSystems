using TinapayanPreweigh.ApplicationCore.Rms;

namespace TinapayanPreweigh.ApplicationCore.Interfaces;

/// <summary>This Windows user's settings on this PC: where TinapayanRMS's Recipe API is.</summary>
public interface ISettingsStore
{
    /// <summary>The saved settings, or RmsSettings.Default when none were saved, or the file can't be read.</summary>
    RmsSettings LoadRms();

    void SaveRms(RmsSettings settings);
}
