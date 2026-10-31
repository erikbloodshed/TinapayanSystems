namespace TinapayanPreweigh.Domain.Entities;

/// <summary>
/// The last sync from TinapayanRMS that went through: when, and how much it copied. One row (Id 1), shared by every PC on
/// the database, replaced by each sync along with the copy.
/// </summary>
public sealed class RecipeSync
{
    public const int OnlyId = 1;

    public int Id { get; set; } = OnlyId;

    public DateTime SyncedAt { get; set; }

    public int MixCount { get; set; }

    public int IngredientCount { get; set; }

    public int ProductCount { get; set; }
}
