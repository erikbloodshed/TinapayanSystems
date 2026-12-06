namespace TinapayanRMS.ApplicationCore.Rules;

/// <summary>A sub-recipe as a batch is made of it: its role's place and its lines, each with the kit it names.</summary>
/// <param name="RoleSortOrder">Its role's place in Settings → Roles: batches are listed in it.</param>
public sealed record BatchSource(int SubRecipeId, string Name, string RoleName, int RoleSortOrder, IReadOnlyList<BatchLine> Lines);

/// <summary>
/// A use of a sub-recipe (BatchRules.Group): a product's section, or a made ingredient made from it, and what it puts in
/// on top, its add-ins and its lines that are its other sections, each with the kit it picked.
/// </summary>
/// <param name="UsedBy">What uses it, as a list names it: "Ube Pandesal", "Butter Icing (in-house ingredient)".</param>
public sealed record BatchUse(string UsedBy, int SubRecipeId, IReadOnlyList<BatchLine> Extras)
{
    /// <summary>
    /// What uses it: the product, or the made ingredient, a saved batch names as a member (ProductionBatchRules.LayOut).
    /// Group doesn't look at it.
    /// </summary>
    public RecordRef? Owner { get; init; }
}

/// <summary>One line of a batch: an ingredient, or another section made apart and put in whole, its grams a batch and its kit.</summary>
/// <param name="ItemId">The ingredient's id, or the section's sub-recipe's.</param>
/// <param name="KitId">The kit it's weighed out into, null for the batch's own.</param>
public sealed record BatchLine(string Name, decimal Grams, int? KitId, int ItemId, bool IsSection = false)
{
    /// <summary>
    /// The stored lines it stands for, whose kit a move on Batches sets: a sub-recipe's line is one, an extra one for each
    /// use of the batch that puts it in.
    /// </summary>
    public IReadOnlyList<KitTarget> Targets { get; init; } = [];
}

/// <summary>The kind of saved record a form edits at length, and a kit's move stamps as saved.</summary>
public enum RecordKind
{
    Products,
    SubRecipes,
    RawMaterials,

    /// <summary>A saved batch, on Batches' Saved tab: no kit's move stamps one.</summary>
    ProductionBatches,
}

/// <summary>A saved record, by its kind and id.</summary>
public sealed record RecordRef(RecordKind Kind, int Id);

/// <summary>The kind of stored line a batch's line can be (KitTarget).</summary>
public enum KitTargetKind
{
    /// <summary>A sub-recipe's line: its owner is the sub-recipe, its place its SortOrder.</summary>
    SubRecipeLine,

    /// <summary>A product's add-in on a section it links: its owner is the usage, its place its SortOrder.</summary>
    ProductAddIn,

    /// <summary>A product's line that is another of its sections: its owner is the usage, its place its Position.</summary>
    ProductSectionLine,

    /// <summary>A made ingredient's add-in: its owner is the made ingredient, its place its SortOrder.</summary>
    MadeAddIn,
}

/// <summary>
/// One stored line a batch's line stands for, as it was read: what a move to another kit writes, and checks is still there
/// as read. By its owner and place rather than its id, as every kind is (a made ingredient's add-ins are read without
/// theirs), and a save of the lines writes them afresh anyway.
/// </summary>
/// <param name="OwnerId">The sub-recipe, the usage, or the made ingredient it's a line of.</param>
/// <param name="Position">Its place among its owner's lines.</param>
/// <param name="ItemId">The ingredient, or the section's sub-recipe, it held as read.</param>
/// <param name="KitIdAsRead">The kit it was in as read; null for the batch's own.</param>
/// <param name="Records">The records it's part of, which a move stamps as saved: the sub-recipe (and the product owning it, if one does), the product, or the made ingredient.</param>
public sealed record KitTarget(KitTargetKind Kind, int OwnerId, int Position, int ItemId, int? KitIdAsRead, IReadOnlyList<RecordRef> Records);

/// <summary>A batch's line for so many batches: its grams times as many.</summary>
public sealed record ScaledBatchLine(BatchLine Line, decimal Total);

/// <summary>
/// One batch (BatchRules.Group): a sub-recipe with the same extras at the same grams, what uses it, and its lines, the
/// sub-recipe's then the extras, each with its kit.
/// </summary>
/// <param name="Key">What tells it from every other batch, kept across reads: the sub-recipe's id and its extras.</param>
/// <param name="Name">"Sweet Dough", "Sweet Dough + Ube Flavour".</param>
/// <param name="ExtraCount">How many of <paramref name="Lines"/>, at the end, are the extras.</param>
public sealed record Batch(string Key, BatchSource SubRecipe, string Name, IReadOnlyList<string> UsedBy, IReadOnlyList<BatchLine> Lines, int ExtraCount)
{
    /// <summary>The extras the uses put in different kits, each with the kit it goes in and what each use picked.</summary>
    public IReadOnlyList<KitConflict> Conflicts { get; init; } = [];

    /// <summary>What it puts in on top of the sub-recipe: its last <see cref="ExtraCount"/> lines.</summary>
    public IEnumerable<BatchLine> Extras => Lines.Skip(Lines.Count - ExtraCount);
}

/// <summary>An extra of a batch its uses put in different kits: the kit it goes in, and each use's pick (null for the batch's own).</summary>
public sealed record KitConflict(string Line, int? KitId, IReadOnlyList<(string UsedBy, int? KitId)> Picks);
