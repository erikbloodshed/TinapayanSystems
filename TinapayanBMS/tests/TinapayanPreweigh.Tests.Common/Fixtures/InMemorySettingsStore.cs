using TinapayanPreweigh.ApplicationCore.Interfaces;
using TinapayanPreweigh.ApplicationCore.Rms;

namespace TinapayanPreweigh.Tests.Common.Fixtures;

/// <summary>Settings kept in memory, for a test that mustn't read or write the user's own settings file.</summary>
public sealed class InMemorySettingsStore(RmsSettings? rms = null) : ISettingsStore
{
    public RmsSettings Rms { get; private set; } = rms ?? RmsSettings.Default;

    public RmsSettings LoadRms() => Rms;

    public void SaveRms(RmsSettings settings) => Rms = settings;
}
