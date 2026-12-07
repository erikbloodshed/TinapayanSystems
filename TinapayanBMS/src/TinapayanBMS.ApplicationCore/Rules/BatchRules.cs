using System.Globalization;
using TinapayanBMS.ApplicationCore.Planning;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Rules;

/// <summary>
/// One batch the products make: a mix with what a product puts on top of it, shared by every product that puts in the same
/// at the same grams, as the plan shares a mix's batches between them (ProductionPlanRules' mix key). A product that adds
/// nothing shares the mix's plain batch.
/// </summary>
/// <param name="Key">The mix and its add-ins, each by ingredient and grams in a fixed order: what tells one batch from another.</param>
/// <param name="Name">"Sweet Dough + Ube Flavour", with the add-ins' grams when another batch adds the same at other grams.</param>
/// <param name="MixName">The mix's own name: a linked sub-assembly's, or else the product's and its section's.</param>
/// <param name="RoleSortOrder">Its role's place in RMS's order of roles; after every role RMS orders when the copy has no such mix.</param>
/// <param name="MixLines">The mix's own lines, grams a batch.</param>
/// <param name="AddIns">What its products put on top, grams a batch.</param>
/// <param name="Products">The products that make it, by name.</param>
public sealed record Batch(
    string Key,
    int SubAssemblyId,
    string Name,
    string MixName,
    string Role,
    int RoleSortOrder,
    IReadOnlyList<WeighLine> MixLines,
    IReadOnlyList<WeighLine> AddIns,
    IReadOnlyList<string> Products)
{
    /// <summary>What a batch is weighed from: the mix's lines, then the add-ins, as the plan's mixing sheet has them.</summary>
    public IReadOnlyList<WeighLine> Lines { get; } = [.. MixLines, .. AddIns];

    /// <summary>What one batch weighs: its lines and add-ins.</summary>
    public decimal BatchWeight => Lines.Sum(l => l.Grams);
}

/// <summary>A batch laid out in its kits for some batches: each group with its lines, and the lines split into more than the recipe has.</summary>
/// <param name="OverSplitNote">What keeps it from being weighed as divided (WorksheetRules.OverSplitNote); null when nothing does.</param>
public sealed record BatchKits(IReadOnlyList<GroupedLines> Kits, string? OverSplitNote);

/// <summary>
/// The Batches screen's rules: the batches the products make, and one laid out in its kits for as many batches as asked.
/// TinapayanRMS's BatchRules (2026-12-05), brought here when RMS dropped them (2026-12-07): its kits are the component
/// groups, a batch's lines in them as the Mixes screen divides the mix (MixDivider), add-ins included.
/// </summary>
public static class BatchRules
{
    /// <summary>
    /// Every batch <paramref name="productIds"/> make between them: each of their sections with lines, shared by key. In the
    /// order of the roles (Settings in RMS), then by mix, its plain batch first, then by name. A composite makes none of its
    /// own: its products make theirs.
    /// </summary>
    /// <param name="mixes">The copy's mixes, for each one's role and its place among the roles.</param>
    public static IReadOnlyList<Batch> Of(PlanningData data, IReadOnlyList<RmsMix> mixes, IReadOnlySet<int> productIds)
    {
        var mixById = mixes.ToDictionary(m => m.Id);
        var uses = new List<(string Key, int ProductId, PlanSection Section, PlanSectionName Names)>();
        foreach (var (productId, recipe) in data.Recipes)
        {
            if (!productIds.Contains(productId) || !data.Products.TryGetValue(productId, out var product))
            {
                continue;
            }

            for (var index = 0; index < recipe.Sections.Count; index++)
            {
                var section = recipe.Sections[index];
                if (section.Lines.Count > 0 && index < product.Sections.Count)
                {
                    uses.Add((ProductionPlanRules.MixKey(section.SubAssemblyId, section.AddIns), productId, section, product.Sections[index]));
                }
            }
        }

        List<WeighLine> LinesOf(IEnumerable<(int IngredientId, decimal Grams)> lines) =>
            [.. lines.Select(l => new WeighLine(l.IngredientId, data.NameOf(l.IngredientId), l.Grams))];

        var batches = uses
            .GroupBy(u => u.Key)
            .Select(g =>
            {
                var first = g.First();
                var names = first.Names;
                var mixName = names.LinkedName ?? $"{data.Products[first.ProductId].Name} {names.SectionName}";
                var mix = mixById.GetValueOrDefault(first.Section.SubAssemblyId);
                return new Batch(
                    g.Key,
                    first.Section.SubAssemblyId,
                    mixName,
                    mixName,
                    mix?.Role ?? names.RoleName,
                    mix?.RoleSortOrder ?? int.MaxValue,
                    LinesOf(first.Section.Lines),
                    LinesOf(first.Section.AddIns),
                    [.. g.Select(u => data.Products[u.ProductId].Name).Distinct().Order(StringComparer.CurrentCultureIgnoreCase)]);
            })
            .ToList();

        // Two batches of one mix with the same add-ins at other grams say the grams; any other names its add-ins only.
        var alike = batches
            .GroupBy(b => (b.SubAssemblyId, string.Join(';', b.AddIns.Select(a => a.IngredientId).Order())))
            .ToDictionary(g => g.Key, g => g.Count());
        return
        [
            .. batches
                .Select(b => b with { Name = NameOf(b, alike[(b.SubAssemblyId, string.Join(';', b.AddIns.Select(a => a.IngredientId).Order()))] > 1) })
                .OrderBy(b => b.RoleSortOrder)
                .ThenBy(b => b.Role, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(b => b.MixName, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(b => b.SubAssemblyId)
                .ThenBy(b => b.AddIns.Count > 0)
                .ThenBy(b => b.Name, StringComparer.CurrentCultureIgnoreCase),
        ];
    }

    /// <summary>
    /// <paramref name="batch"/>'s lines in their kits for <paramref name="batches"/> batches: divided as the Mixes screen
    /// divides the mix, every grams times the batches. Refused unless the batches are whole, or a half one on top, as
    /// Prepare weighs them.
    /// </summary>
    public static BatchKits KitsFor(Batch batch, decimal batches, MixDivider divider, IReadOnlyCollection<ComponentGroup> groups)
    {
        PackRules.BatchFractions(batch.Name, batches);
        var division = divider.Divide(batch.SubAssemblyId, batch.Lines, 1m, groups);
        return new BatchKits(
            [.. division.Groups.Select(g => new GroupedLines(g.Group, [.. g.Lines.Select(l => l with { Grams = l.Grams * batches })]))],
            WorksheetRules.OverSplitNote([(batch.Name, division)]));
    }

    private static string NameOf(Batch batch, bool withGrams) =>
        batch.AddIns.Count == 0
            ? batch.MixName
            : $"{batch.MixName} + {string.Join(", ", batch.AddIns.Select(a => withGrams ? string.Create(CultureInfo.CurrentCulture, $"{a.Ingredient} {a.Grams:#,0.####} g") : a.Ingredient))}";
}
