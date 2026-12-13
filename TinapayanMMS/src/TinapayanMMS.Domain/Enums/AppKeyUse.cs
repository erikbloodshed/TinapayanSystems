namespace TinapayanMMS.Domain.Enums;

/// <summary>What a connected app's key opens (docs/adr/0038, docs/adr/0039), and nothing else. Stored by its number.</summary>
public enum AppKeyUse
{
    /// <summary>Production's requisitions and the stock they ask for: TinapayanBMS's.</summary>
    Production = 0,

    /// <summary>The price list, to read: TinapayanRMS's.</summary>
    Prices = 1,
}
