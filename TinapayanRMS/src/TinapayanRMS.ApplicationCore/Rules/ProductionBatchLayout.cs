namespace TinapayanRMS.ApplicationCore.Rules;

/// <summary>
/// A saved batch laid out (ProductionBatchRules.LayOut): its recipe's lines by kit for so many batches, and each member's
/// share, with what it puts in on top.
/// </summary>
/// <param name="Kits">The recipe's lines times the batch's multiplier times the count, by kit (BatchRules.KitsOf).</param>
/// <param name="RecipeWeight">The recipe's own batch weight in grams, one of it: what a member's extras are stated against.</param>
/// <param name="Shares">Each member, in the batch's order.</param>
public sealed record ProductionBatchLayout(IReadOnlyList<KitGroup<ScaledBatchLine>> Kits, decimal RecipeWeight, IReadOnlyList<MemberShare> Shares)
{
    /// <summary>The members that no longer use the recipe (relinked, or a product deleted, since the batch was saved).</summary>
    public IEnumerable<MemberShare> Stale => Shares.Where(s => s.IsStale);
}

/// <summary>
/// One member of a saved batch: the product or made ingredient sharing it, and its extras (add-ins, and lines that are its
/// other sections), each in its kit, at its grams per <see cref="ProductionBatchLayout.RecipeWeight"/> of the base taken,
/// as its recipe states them. None when it puts nothing in on top, or no longer uses the recipe.
/// </summary>
/// <param name="IsStale">It no longer uses the recipe: the batch's next Save refuses it until it's unticked.</param>
public sealed record MemberShare(RecordRef Owner, string Name, IReadOnlyList<BatchLine> Extras, bool IsStale);

/// <summary>A member of a saved batch as read: what it is, and its name.</summary>
public sealed record BatchMember(RecordRef Owner, string Name);
