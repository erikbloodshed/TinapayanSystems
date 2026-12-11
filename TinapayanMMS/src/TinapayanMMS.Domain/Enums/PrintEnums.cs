namespace TinapayanMMS.Domain.Enums;

/// <summary>The paper a printout is laid out for (Settings → Printing). Its size is PrintRules.PaperSizeOf's.</summary>
public enum PaperSize
{
    /// <summary>210 × 297 mm.</summary>
    A4,

    /// <summary>8.5 × 11 in, short bond.</summary>
    Letter,

    /// <summary>8.5 × 13 in, long bond: what most of the Philippines calls long.</summary>
    LongBond,

    /// <summary>8.5 × 14 in.</summary>
    Legal,
}

/// <summary>Which way up the paper is (Settings → Printing).</summary>
public enum PaperOrientation
{
    /// <summary>Taller than wide.</summary>
    Portrait,

    /// <summary>Wider than tall: the paper turned on its side.</summary>
    Landscape,
}

/// <summary>How much blank paper is left around a printout's page (Settings → Printing), in PrintRules.MarginsOf.</summary>
public enum PageMargins
{
    /// <summary>14 mm, 16 mm at the foot, under the page number.</summary>
    Normal,

    /// <summary>8 mm, 12 mm at the foot: more on each page.</summary>
    Narrow,

    /// <summary>20 mm, 22 mm at the foot: room to write notes in.</summary>
    Wide,
}

/// <summary>How big a printout's type is (Settings → Printing), as a share of the normal size in PrintRules.TypeScaleOf.</summary>
public enum PrintTypeSize
{
    /// <summary>10.5 pt body text.</summary>
    Normal,

    /// <summary>A tenth smaller: more rows on each page.</summary>
    Compact,

    /// <summary>A fifth larger: easier to read at arm's length.</summary>
    Large,
}
