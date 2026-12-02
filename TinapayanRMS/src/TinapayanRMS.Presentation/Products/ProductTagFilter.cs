using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Presentation.Products;

/// <summary>
/// What the Products list's tag filter shows (ProductListFilters.TagFilter): every product, those carrying a tag, or those
/// carrying none, each in its folder. A tag isn't a folder or a category: its products are found wherever they're filed.
/// </summary>
public closed record ProductTagFilter
{
    /// <summary>What the picker shows for it.</summary>
    public abstract string Label { get; }

    /// <summary>Whether it shows a product carrying <paramref name="tagIds"/>.</summary>
    public abstract bool Shows(IReadOnlyList<int> tagIds);

    public sealed override string ToString() => Label;

    /// <summary>Every product: no filter.</summary>
    public sealed record All : ProductTagFilter
    {
        public override string Label => "All tags";

        public override bool Shows(IReadOnlyList<int> tagIds) => true;
    }

    /// <summary>The products carrying one tag.</summary>
    public sealed record Tag(int Id, string Name) : ProductTagFilter
    {
        public override string Label => Name;

        public override bool Shows(IReadOnlyList<int> tagIds) => tagIds.Contains(Id);
    }

    /// <summary>The products carrying no tag.</summary>
    public sealed record Untagged : ProductTagFilter
    {
        public override string Label => "Untagged";

        public override bool Shows(IReadOnlyList<int> tagIds) => tagIds.Count == 0;
    }

    /// <summary>The picker's choices: every product, each of <paramref name="tags"/> in their order, then the untagged.</summary>
    public static IReadOnlyList<ProductTagFilter> ChoicesFor(IEnumerable<ProductTag> tags) =>
        [new All(), .. tags.Select(t => new Tag(t.Id, t.Name)), new Untagged()];
}
