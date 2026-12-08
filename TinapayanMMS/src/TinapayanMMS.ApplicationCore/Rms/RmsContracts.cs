namespace TinapayanMMS.ApplicationCore.Rms;

// TinapayanRMS's Recipe API records (/api/v1), the few MMS reads, copied from its Contracts/RecipeContracts.cs as
// TinapayanBMS has them. They travel as JSON in camelCase, so a field RMS adds later is ignored here.

/// <summary>What /status answers: the app's name and its API's version.</summary>
public sealed record RmsStatus(string App, int ApiVersion);

/// <summary>A refusal's text.</summary>
public sealed record RmsError(string Error);

/// <summary>A raw material: an ingredient or a packaging material.</summary>
/// <param name="Type">Ingredient or Packaging.</param>
/// <param name="Unit">Its base unit's abbreviation: "g" for an ingredient, "pc" or "m" for packaging.</param>
/// <param name="BuyUnit">What it's bought in, "sack"; null with no price.</param>
/// <param name="BaseUnitsPerBuyUnit">Base units in one: 25,000 for a 25 kg sack.</param>
public sealed record RmsMaterial(int Id, string Name, string Type, string Unit, decimal CostPerBaseUnit, string? BuyUnit, decimal BaseUnitsPerBuyUnit, decimal? BuyUnitPrice);

/// <summary>TinapayanRMS's Recipe API, as MMS Server reads it (docs/adr/0020). Read only.</summary>
public interface IRmsRecipeSource
{
    Task<RmsStatus> GetStatusAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<RmsMaterial>> GetMaterialsAsync(CancellationToken cancellationToken);
}
