using TinapayanRMS.ApplicationCore.Interfaces;

namespace TinapayanRMS.Presentation.Tests.Fixtures;

/// <summary>A choice of database that keeps nothing: <paramref name="open"/> is installed and open, and what's chosen is only remembered.</summary>
public sealed class StayingChoice(string open, string? installed = null) : IDatabaseChoice
{
    public List<string> Chosen { get; } = [];

    public string Installed => installed ?? open;

    public string Open => open;

    public void Choose(string name) => Chosen.Add(name);
}
