namespace TinapayanPreweigh.Domain.Entities;

/// <summary>
/// Part of one ingredient of one mix, weighed into one component group: the user's division of the mix's batch. A part
/// with grams takes that much of the line, per batch; the line's one part without grams takes the rest of it, so a recipe
/// changed in RMS changes the rest only. A line with no parts goes whole into the first group (MixDivider). The RMS ids
/// are TinapayanRMS's, which this database can't hold a foreign key to; CachedName keeps what the line was called.
/// </summary>
public sealed class MixLinePart
{
    public int Id { get; set; }

    /// <summary>The mix (RMS sub-assembly) the line is in.</summary>
    public int RmsSubAssemblyId { get; set; }

    public int RmsIngredientId { get; set; }

    public int GroupId { get; set; }

    public ComponentGroup? Group { get; set; }

    /// <summary>How much of the line this part takes in one batch; null for the part that takes the rest.</summary>
    public decimal? Grams { get; set; }

    /// <summary>The "mix: ingredient" name when it was divided.</summary>
    public string CachedName { get; set; } = string.Empty;
}
