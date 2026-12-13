namespace TinapayanMMS.Domain.Enums;

/// <summary>What an item's net weight is typed in (docs/adr/0040). Stored by its number.</summary>
public enum WeightUnit
{
    Gram = 0,
    Kilogram = 1,
}

/// <summary>What an item's length, width and height are typed in (docs/adr/0040). Stored by its number.</summary>
public enum LengthUnit
{
    Centimeter = 0,
    Millimeter = 1,
    Meter = 2,
    Inch = 3,
}
