using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.Domain.Entities;

/// <summary>
/// What one of an item's standard unit measures (docs/adr/0040), each kept as it was typed, in its own unit, and null when
/// it wasn't: a tin's net weight, a roll's length, a box's sides. Nothing of MMS's is worked out from them: TinapayanRMS
/// reads the weight and the length, to know how much of a raw material one is.
/// </summary>
public sealed record ItemMeasurements
{
    public static ItemMeasurements None { get; } = new();

    /// <summary>What's in it, without what it comes in: a tin's milk, not the tin.</summary>
    public decimal? NetWeight { get; init; }

    public WeightUnit NetWeightUnit { get; init; }

    public decimal? Length { get; init; }

    public LengthUnit LengthUnit { get; init; }

    public decimal? Width { get; init; }

    public LengthUnit WidthUnit { get; init; }

    public decimal? Height { get; init; }

    public LengthUnit HeightUnit { get; init; }
}
