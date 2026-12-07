namespace TinapayanBMS.Domain.Entities;

/// <summary>
/// A product sharing a saved batch. It carries the batch's mix too, so that a product is in one saved batch of a mix at
/// most is an index of its own.
/// </summary>
public sealed class SavedBatchMember
{
    public int Id { get; set; }

    public int SavedBatchId { get; set; }

    public int RmsSubAssemblyId { get; set; }

    public int RmsProductId { get; set; }

    /// <summary>The product's name as it was last saved, for when the copy of RMS no longer has it.</summary>
    public string ProductName { get; set; } = string.Empty;
}
