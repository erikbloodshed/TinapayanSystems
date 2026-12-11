namespace TinapayanBMS.Domain.Entities;

/// <summary>
/// A mix whose division into component groups has been saved on the Mixes screen: the one row its parts (MixLinePart) are
/// saved under. Its Version (PostgreSQL's xmin) moves on with every Save of the mix, so a Save over one made since the form
/// opened the mix, on another PC or in another tab, is refused rather than written over. A mix nobody has saved a division
/// of has none. RmsSubAssemblyId is TinapayanRMS's, which this database can't hold a foreign key to; CachedName keeps what
/// the mix was called.
/// </summary>
public sealed class DividedMix
{
    /// <summary>The mix (RMS sub-assembly): the key, one row for each mix.</summary>
    public int RmsSubAssemblyId { get; set; }

    /// <summary>The mix's name when its division was last saved.</summary>
    public string CachedName { get; set; } = string.Empty;

    /// <summary>PostgreSQL's xmin: a Save sends the version it opened, and is refused over a newer one.</summary>
    public uint Version { get; set; }
}
