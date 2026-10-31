using TinapayanPreweigh.Domain.Enums;

namespace TinapayanPreweigh.Domain.Entities;

/// <summary>One recording of weighed packs: the worksheet's mixes, weighed out together and recorded with one press.</summary>
public sealed class PrepSession
{
    public const int SourceDescriptionMaxLength = 300;

    public int Id { get; set; }

    public DateTime PreparedAt { get; set; }

    public PrepSource Source { get; set; }

    /// <summary>What the worksheet was for: "Saturday (plan)", "Pandesal × 1,150", or the mixes picked.</summary>
    public string SourceDescription { get; set; } = string.Empty;

    /// <summary>The day the packs are for: a saved plan's day, when it has one.</summary>
    public DateOnly? ForDate { get; set; }

    public List<Pack> Packs { get; set; } = [];
}
