using TinapayanPreweigh.ApplicationCore.Interfaces;
using TinapayanPreweigh.ApplicationCore.Planning;
using TinapayanPreweigh.ApplicationCore.Rms;

namespace TinapayanPreweigh.Tests.Common.Fixtures;

/// <summary>Settings kept in memory, for a test that mustn't read or write the user's own settings file.</summary>
public sealed class InMemorySettingsStore(RmsSettings? rms = null) : ISettingsStore
{
    public RmsSettings Rms { get; private set; } = rms ?? RmsSettings.Default;

    public PlanDraft? Plan { get; private set; }

    public RmsSettings LoadRms() => Rms;

    public void SaveRms(RmsSettings settings) => Rms = settings;

    public PlanDraft? LoadPlanDraft() => Plan;

    public void SavePlanDraft(PlanDraft? draft) => Plan = draft;

    public bool VimKeys { get; private set; }

    public bool LoadVimKeys() => VimKeys;

    public void SaveVimKeys(bool on) => VimKeys = on;
}
