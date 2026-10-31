namespace TinapayanPreweigh.Domain.Enums;

/// <summary>Where a prep session's list of mixes came from.</summary>
public enum PrepSource
{
    /// <summary>Mixes picked by hand, each with its batches.</summary>
    Mixes,

    /// <summary>A product and how many units of it, planned by TinapayanRMS.</summary>
    Product,

    /// <summary>A saved Production Plan in TinapayanRMS.</summary>
    Plan,
}
