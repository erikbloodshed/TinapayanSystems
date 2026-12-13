namespace TinapayanBMS.Domain.Entities;

/// <summary>
/// Where the raw materials on these cards are kept: the pre-weigh department, the one there is, seeded and kept. The
/// warehouse's are TinapayanMMS's.
/// </summary>
public sealed class StockLocation
{
    public const int NameMaxLength = 60;

    /// <summary>The pre-weigh department's row, seeded.</summary>
    public const int PreWeighId = 1;

    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;
}
