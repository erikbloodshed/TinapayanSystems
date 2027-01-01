using System.Text.Json;
using System.Text.Json.Serialization;
using Tinapayan.Shared.Core.Rules;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Enums;

namespace TinapayanRMS.ApplicationCore.Interfaces;

/// <summary>
/// A product as one Save left it, for its version history (ProductVersion.Content): its recipe, packaging, costing and
/// price, and every material it used with that moment's costs. It points at nothing it can't do without, so a material,
/// sub-recipe, role or product deleted since leaves it readable; the ids are kept for Restore and for telling sections
/// and lines apart. The name, description and category are kept for display only: they aren't part of a version's
/// recipe (ProductVersionRules.Changes).
/// </summary>
public sealed record ProductVersionContent
{
    /// <summary>
    /// The shape written today. A later change of shape bumps it, so an old snapshot can still be read. 2: each section
    /// keeps its label (VersionSection.Label), which 1 read from the sub-recipe's name. 3: the VAT is the business's
    /// (<see cref="VatPercent"/>), where 2 and before kept the product's own in its costing. 4: a section could go whole into
    /// another (VersionSection.GoesIntoSubRecipeId), which before 4 none did. 5: a section can be on another's lines, in
    /// grams (VersionSection.SectionLines), which replaced 4's; <see cref="FromJson"/> reads a 4 as lines of the whole batch.
    /// 6: a section the others use can be unlocked (VersionSection.IsUnlocked), which before 6 none was, so an older one reads
    /// as locked. 7: a section can have a place among its role's (VersionSection.SortOrder), which before 7 none had, so an
    /// older one reads in the order its role's were saved.
    /// </summary>
    public const int CurrentSchema = 7;

    public int Schema { get; init; } = CurrentSchema;

    /// <summary>What the product was called then, which a section's label is read against (SubRecipeRules.SectionLabel).</summary>
    public string ProductName { get; init; } = string.Empty;

    public bool IsComposite { get; init; }

    /// <summary>How many finished pieces one sellable unit held (Product.QuantityRequired).</summary>
    public int QuantityRequired { get; init; } = 1;

    public decimal? CurrentPrice { get; init; }

    /// <summary>A composite's products brought their own packaging too (Product.IncludesComponentPackaging).</summary>
    public bool IncludesComponentPackaging { get; init; }

    /// <summary>How many sellable units its bulk pack held (Product.BulkPackagingQuantity); null with no bulk packaging.</summary>
    public int? BulkPackagingQuantity { get; init; }

    /// <summary>Its costing percentages; null when it had none saved, which prices as all zero.</summary>
    public VersionCosting? Costing { get; init; }

    /// <summary>
    /// The business-wide Wastage % it was priced with then (CostingDefaults.WastagePercent); null for a version saved before
    /// there was one, which prices with none. Not part of its recipe (ProductVersionRules.IsSameRecipe): it's the business's,
    /// like a material's price. A version saved before then has a ShrinkagePercent on each section, which is ignored.
    /// </summary>
    public decimal? WastagePercent { get; init; }

    /// <summary>
    /// The business's VAT it was priced with then (CostingDefaults.VatPercent); null for a version saved while each product had
    /// its own, which its costing kept (VersionCosting.VatPercent). Not part of its recipe, as the wastage isn't.
    /// </summary>
    public decimal? VatPercent { get; init; }

    /// <summary>The VAT it was priced with then: the business's, or before that its costing's own; 0 when it had none.</summary>
    public decimal VatThen => VatPercent ?? Costing?.VatPercent ?? 0m;

    /// <summary>Its sub-recipes, in the order they were read.</summary>
    public IReadOnlyList<VersionSection> Sections { get; init; } = [];

    /// <summary>What its packaging linked, or null for its own lines.</summary>
    public VersionPackagingLink? PackagingLink { get; init; }

    /// <summary>The packaging lines it showed: its own, or those its link brought, resolved; then its bulk packaging's (IsBulk).</summary>
    public IReadOnlyList<VersionPackagingLine> PackagingLines { get; init; } = [];

    /// <summary>A composite's products, each with what one of it brought then; none for a product of sub-recipes.</summary>
    public IReadOnlyList<VersionComponent> Components { get; init; } = [];

    /// <summary>Every material its lines, add-ins and packaging used, with its costs then.</summary>
    public IReadOnlyList<VersionMaterial> Materials { get; init; } = [];

    public string ToJson() => JsonSerializer.Serialize(this, ProductVersionJsonContext.Default.ProductVersionContent);

    /// <summary>
    /// The snapshot <paramref name="json"/> holds, with a schema 4 section that went whole into another read as a line of its
    /// whole batch on that one's (<see cref="WithFoldsAsLines"/>). Refused when it can't be read.
    /// </summary>
    public static ProductVersionContent FromJson(string json)
    {
        try
        {
            var content = JsonSerializer.Deserialize(json, ProductVersionJsonContext.Default.ProductVersionContent)
                ?? throw new BusinessRuleException("This version's record is empty.");
            return content.WithFoldsAsLines();
        }
        catch (JsonException)
        {
            throw new BusinessRuleException("This version's record cannot be read.");
        }
    }

    /// <summary>
    /// A schema 4 snapshot's sections that went whole into another (VersionSection.GoesIntoSubRecipeId) as what they are
    /// today: a line on that one's of the section's whole batch, its lines, add-ins and whatever went into it, after that
    /// one's lines, or a linked one's add-ins. So a version saved then reads, compares and restores as it costed.
    /// </summary>
    private ProductVersionContent WithFoldsAsLines()
    {
        if (Sections.All(s => s.GoesIntoSubRecipeId is null))
        {
            return this;
        }

        var indexOf = Sections.Select((s, i) => (s.SubRecipeId, i)).ToDictionary(p => p.SubRecipeId, p => p.i);
        int? TargetOf(int i) =>
            Sections[i].GoesIntoSubRecipeId is { } id && id != Sections[i].SubRecipeId && indexOf.TryGetValue(id, out var target) ? target : null;
        var weights = new decimal?[Sections.Count];
        var working = new bool[Sections.Count];
        decimal WholeBatch(int i)
        {
            if (weights[i] is { } done)
            {
                return done;
            }

            working[i] = true;
            var section = Sections[i];
            var weight = section.Lines.Sum(l => l.Grams) + section.AddIns.Sum(a => a.Grams)
                + Enumerable.Range(0, Sections.Count).Where(j => TargetOf(j) == i && !working[j]).Sum(WholeBatch);
            working[i] = false;
            weights[i] = weight;
            return weight;
        }

        return this with
        {
            Sections =
            [
                .. Sections.Select((section, i) =>
                {
                    var foldedIn = Enumerable.Range(0, Sections.Count).Where(j => TargetOf(j) == i && WholeBatch(j) > 0).ToList();
                    var first = section.IsOwn ? section.Lines.Count : section.AddIns.Count;
                    return section with
                    {
                        GoesIntoSubRecipeId = null,
                        SectionLines =
                        [
                            .. section.SectionLines ?? [],
                            .. foldedIn.Select((j, n) => new VersionSectionLine(Sections[j].SubRecipeId, WholeBatch(j), null, first + n)),
                        ],
                    };
                }),
            ],
        };
    }
}

/// <summary>
/// A version snapshot's JSON, written and read by code generated at compile time rather than by reflection: enums by name
/// and nulls left out, the format every snapshot in the database was written in.
/// </summary>
[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, UseStringEnumConverter = true)]
[JsonSerializable(typeof(ProductVersionContent))]
internal sealed partial class ProductVersionJsonContext : JsonSerializerContext;

/// <summary>The costing percentages (CostingParameters).</summary>
/// <param name="MarkupPercent">The markup on cost, stored by its name before 2026-11-22, "MarginPercent", as every snapshot written since the first was.</param>
/// <param name="VatPercent">The product's own VAT, in a snapshot from before VAT was the business's (ProductVersionContent.VatPercent); null since.</param>
public sealed record VersionCosting(
    decimal LaborPercent, decimal OverheadPercent, decimal AdministrativePercent, [property: JsonPropertyName("MarginPercent")] decimal MarkupPercent, decimal? VatPercent = null);

/// <summary>
/// One sub-recipe in the recipe, as the product used it: its own (<see cref="IsOwn"/>) or linked, at the product's piece
/// size, with the sub-recipe's lines as they were then and the product's own add-ins on top. Its sub-recipe's id and name,
/// and every other one's id in a snapshot, keep the JSON names they had while sub-recipes were called sub-assemblies
/// (before 2026-12-05), as every snapshot in the database has them.
/// </summary>
/// <param name="Label">
/// What it went by beside its role in the recipe, "Cheese"; null for one that went by its role alone, and in a snapshot
/// from before schema 2, which read it from <paramref name="SubRecipeName"/> instead (<see cref="LabelIn"/>).
/// </param>
/// <param name="GoesIntoSubRecipeId">
/// Schema 4 only: the sub-recipe of the recipe's other section it went into whole, as that one's <see cref="SubRecipeId"/>
/// here. Read as a line on that one's (ProductVersionContent.FromJson), and never written since.
/// </param>
/// <param name="SectionLines">
/// The recipe's other sections on its lines, or a linked one's add-ins (UsageSectionLine), each by that one's
/// <see cref="SubRecipeId"/> here; null or empty for none, and in every snapshot before schema 5.
/// </param>
/// <param name="IsUnlocked">
/// True when the recipe's other sections used it and it was unlocked (ProductSubRecipeUsage.IsUnlocked); null otherwise,
/// and in every snapshot before schema 6.
/// </param>
/// <param name="SortOrder">
/// Its place among the recipe's sections of its role (ProductSubRecipeUsage.SortOrder), once a tab was dragged; null
/// otherwise, and in every snapshot before schema 7.
/// </param>
public sealed record VersionSection(
    [property: JsonPropertyName("SubAssemblyId")] int SubRecipeId,
    [property: JsonPropertyName("SubAssemblyName")] string SubRecipeName,
    bool IsOwn,
    VersionRole Role,
    UsageAuthoredField AuthoredField,
    decimal AuthoredValue,
    IReadOnlyList<VersionLine> Lines,
    IReadOnlyList<VersionAddIn> AddIns,
    string? Label = null,
    [property: JsonPropertyName("GoesIntoSubAssemblyId")] int? GoesIntoSubRecipeId = null,
    IReadOnlyList<VersionSectionLine>? SectionLines = null,
    bool? IsUnlocked = null,
    int? SortOrder = null)
{
    /// <summary>
    /// What it went by beside its role in <paramref name="productName"/>'s recipe: its <see cref="Label"/>, or in a
    /// snapshot from before schema 2, what its name gives (SubRecipeRules.SectionLabel).
    /// </summary>
    public string? LabelIn(string productName, int schema) =>
        schema >= 2 ? Label : SubRecipeRules.SectionLabel(SubRecipeName, productName, Role.Name);
}

public sealed record VersionRole(int Id, string Name, int SortOrder, bool IsPackaging, bool IsProductOwned);

public sealed record VersionLine(int IngredientId, decimal Grams, bool IsFormulaBase, decimal? AuthoredBakersPercent);

public sealed record VersionAddIn(int IngredientId, decimal Grams);

/// <summary>
/// A line of a section that was another of the recipe's sections (UsageSectionLine), by that one's
/// <see cref="VersionSection.SubRecipeId"/> in the same snapshot, at its place among the lines (or a linked one's add-ins).
/// </summary>
public sealed record VersionSectionLine([property: JsonPropertyName("SubAssemblyId")] int SubRecipeId, decimal Grams, decimal? AuthoredBakersPercent, int Position);

/// <summary>Another product's packaging (<see cref="ProductId"/>) or a packaging set (<see cref="SubRecipeId"/>), by the name it had.</summary>
public sealed record VersionPackagingLink(int? ProductId, [property: JsonPropertyName("SubAssemblyId")] int? SubRecipeId, string Name);

/// <summary>
/// A packaging line, its quantity per sellable unit in <see cref="Unit"/> (a standard unit of the material's kind, since
/// 2026-12-04) or, when null, its base unit; or with <see cref="IsBulk"/>, a line of its bulk packaging, its quantity per
/// bulk pack (2026-11-10: a version saved before reads as none). A version saved before 2026-12-04 names the line's unit as
/// one of the material's alternative units instead (<see cref="UnitId"/>, in <see cref="VersionMaterial.Units"/>): read it
/// through <see cref="InUnitOfMeasure"/>.
/// </summary>
public sealed record VersionPackagingLine(int MaterialId, int? UnitId, decimal QtyPerUnit, bool IsBulk = false, VersionUnitOfMeasure? Unit = null)
{
    /// <summary>
    /// The line as one in a unit of measure, or in its base unit for none, whichever way its version recorded it: an
    /// alternative unit (<see cref="UnitId"/>) is its unit of measure when that's a standard unit of the material's kind
    /// holding as much (an inch of tape measured in millimetres), else the quantity it held in base units. A method, not a
    /// property, so the version's JSON doesn't carry it.
    /// </summary>
    public (VersionUnitOfMeasure? Unit, decimal QtyPerUnit) InUnitOfMeasure(VersionMaterial? material)
    {
        if (UnitId is not { } unitId)
        {
            return (Unit, QtyPerUnit);
        }

        if (material?.Units.FirstOrDefault(u => u.Id == unitId) is not { } recorded)
        {
            return (null, QtyPerUnit);
        }

        var standardSize = StandardUnitRules.BaseUnitsPerUnit(recorded.UnitOfMeasure.ToUnitOfMeasure(), material.Type, material.BaseUnit?.ToUnitOfMeasure());
        return standardSize == recorded.BaseUnitsPerUnit
            ? (recorded.UnitOfMeasure, QtyPerUnit)
            : (null, UnitConversionRules.ToBaseQuantity(QtyPerUnit, recorded.BaseUnitsPerUnit));
    }

    /// <summary>The line's quantity in the material's base unit, as its version had the material (<see cref="InUnitOfMeasure"/>).</summary>
    public decimal BaseQuantity(VersionMaterial? material) =>
        InUnitOfMeasure(material) is (Unit: { } unit, var qty) && material is not null
            ? UnitConversionRules.ToBaseQuantity(qty, StandardUnitRules.BaseUnitsPerUnit(unit.ToUnitOfMeasure(), material.Type, material.BaseUnit?.ToUnitOfMeasure()))
            : InUnitOfMeasure(material).QtyPerUnit;
}

/// <summary>One product in a composite, and what one sellable unit of it brought at each basis (SavedProductReader's ComponentCosts).</summary>
public sealed record VersionComponent(
    int ProductId,
    string ProductName,
    int Quantity,
    decimal RecipeBuffered,
    decimal RecipeUnbuffered,
    decimal PackagingBuffered,
    decimal PackagingUnbuffered);

/// <summary>
/// A raw material as it was costed then: per base unit, buffered and not, and, in a version saved before 2026-12-04, its
/// alternative units, which that version's packaging lines may name (none since).
/// </summary>
public sealed record VersionMaterial(
    int Id,
    string Name,
    RawMaterialType Type,
    VersionUnitOfMeasure? BaseUnit,
    decimal CostPerBaseUnit,
    decimal BufferedCostPerBaseUnit,
    IReadOnlyList<VersionMaterialUnit> Units);

public sealed record VersionUnitOfMeasure(int Id, string Name, string Abbreviation)
{
    /// <summary>As the entity, for the rules that read one (StandardUnitRules). A method, so the version's JSON doesn't carry it.</summary>
    public Domain.Entities.UnitOfMeasure ToUnitOfMeasure() => new() { Id = Id, Name = Name, Abbreviation = Abbreviation };
}

/// <summary>
/// One of a material's alternative units, as a version saved before they were retired (2026-12-04) recorded it: how many
/// base units one of it holds. Kept so those versions still read; nothing records one now.
/// </summary>
public sealed record VersionMaterialUnit(int Id, VersionUnitOfMeasure UnitOfMeasure, decimal BaseUnitsPerUnit, string? Description);
