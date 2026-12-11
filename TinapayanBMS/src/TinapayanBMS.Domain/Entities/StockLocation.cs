using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.Domain.Entities;

/// <summary>
/// Where raw materials are kept: one of primary storage's locations, each with its own stock cards, or the pre-weigh
/// department, of which there's one, seeded and kept.
/// </summary>
public sealed class StockLocation
{
    public const int NameMaxLength = 60;

    /// <summary>The pre-weigh department's row, seeded.</summary>
    public const int PreWeighId = 1;

    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public StockStore Store { get; set; }

    public bool IsActive { get; set; } = true;

    public uint Version { get; set; }
}
