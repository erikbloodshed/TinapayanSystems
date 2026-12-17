namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>
/// An item's standard unit changed with a conversion (docs/adr/0044): the item, its old unit and its new, each
/// with how it's shown, how many of the new one of the old is, and who changed it.
/// </summary>
public sealed record StandardUnitChange(int ItemId, string ItemName, int FromUnitId, string From, int ToUnitId, string To, decimal PerOld, int ByUserId);

/// <summary>
/// One of an item's figures a change of standard unit multiplies: a quantity in standard units, or a unit's factor (how many
/// standard units one is), and where it's kept, as a refusal says it: "on RR-2026-0012", "on hand".
/// </summary>
public sealed record ConvertedFigure(decimal Value, bool IsFactor, string Where);
