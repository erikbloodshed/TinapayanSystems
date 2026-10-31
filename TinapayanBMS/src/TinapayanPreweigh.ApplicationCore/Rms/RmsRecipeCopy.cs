namespace TinapayanPreweigh.ApplicationCore.Rms;

/// <summary>
/// Everything one sync read from TinapayanRMS's Recipe API, all of it read before any of it is saved, so the copy is
/// replaced whole or not at all (IRecipeCopyRepository.ReplaceAsync).
/// </summary>
public sealed record RmsRecipeCopy(
    IReadOnlyList<RmsCategory> Categories,
    IReadOnlyList<RmsIngredient> Ingredients,
    IReadOnlyList<RmsBomLine> Boms,
    IReadOnlyList<RmsMaterial> Materials,
    IReadOnlyList<RmsMixDetail> Mixes,
    IReadOnlyList<RmsProduct> Products,
    IReadOnlyList<RmsProductRecipe> Recipes);
