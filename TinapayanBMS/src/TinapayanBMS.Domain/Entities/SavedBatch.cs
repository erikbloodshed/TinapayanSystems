namespace TinapayanBMS.Domain.Entities;

/// <summary>
/// A batch saved under a name (the Batches screen's Saved tab): one RMS mix mixed at a multiple of itself, and the products
/// that share it, each in one saved batch of a mix at most. TinapayanRMS's saved batches (2026-12-07), brought here when RMS
/// dropped them. How many of it to make, and how much of it each product takes, is for the orders to say.
/// </summary>
public sealed class SavedBatch
{
    public const int NameMaxLength = 100;

    public int Id { get; set; }

    /// <summary>What it's called in the list, "Sweet Dough for the rolls"; no two alike.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The RMS mix it is, picked as it's made and fixed after.</summary>
    public int RmsSubAssemblyId { get; set; }

    /// <summary>The mix's name as it was last saved, for when the copy of RMS no longer has it.</summary>
    public string MixName { get; set; } = string.Empty;

    /// <summary>How many of the mix's batches one of it is: 2 mixes the recipe twice over.</summary>
    public decimal Multiplier { get; set; } = 1m;

    public List<SavedBatchMember> Members { get; set; } = [];

    /// <summary>PostgreSQL's xmin (SavedVersionRules).</summary>
    public uint Version { get; set; }
}
