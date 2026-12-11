using System.Collections.ObjectModel;
using System.Globalization;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Presentation.Mixes;

/// <summary>
/// One group's part of one of a mix's lines on a Mixes form: the whole line, or what of it is weighed into that group when
/// it's split between several, as the form's division has it, saved or not. Its row's Group picker moves the part. A class,
/// not a record: a table keys its rows by them, and RMS may list an ingredient twice, whose parts would be equal records.
/// </summary>
/// <param name="category">Its RMS ingredient category; empty when RMS no longer lists the ingredient.</param>
/// <param name="grams">This part's grams in one batch.</param>
/// <param name="lineGrams">The whole line's grams in one batch, as RMS's recipe has it.</param>
/// <param name="isSplit">Whether the line is split between groups, so this is only part of it.</param>
/// <param name="group">The group the part is in.</param>
public sealed class MixLineRow(
    int ingredientId, string ingredient, string category, decimal grams, decimal lineGrams, bool isSplit, ComponentGroup group)
{
    public int IngredientId { get; } = ingredientId;

    public string Ingredient { get; } = ingredient;

    public string Category { get; } = category;

    public decimal Grams { get; } = grams;

    public decimal LineGrams { get; } = lineGrams;

    public bool IsSplit { get; } = isSplit;

    public ComponentGroup Group { get; } = group;

    /// <summary>The group the part is in, by id.</summary>
    public int GroupId => Group.Id;

    /// <summary>"Part of 1,200 g" for a split line's part; empty for a whole line.</summary>
    public string SplitText => IsSplit ? string.Create(CultureInfo.CurrentCulture, $"Part of {LineGrams:#,0.#} g") : string.Empty;
}

/// <summary>
/// One of the add-ins the products and made ingredients put on top of a mix, on its Mixes form: weighed whole into its
/// group, whatever its grams, which differ from one product to another. An add-in that's also one of the mix's own
/// ingredients goes with that line's rest (<see cref="WithLine"/>), and has no group of its own to pick.
/// </summary>
/// <param name="usedBy">"Ube Pandesal 120 g, Ube Roll 80 g": who puts it in and at what grams a batch.</param>
/// <param name="group">The group it's weighed into.</param>
/// <param name="withLine">It's one of the mix's own ingredients too, and goes into the group holding that line's rest.</param>
public sealed class MixAddInRow(int ingredientId, string ingredient, string category, string usedBy, ComponentGroup group, bool withLine)
{
    public int IngredientId { get; } = ingredientId;

    public string Ingredient { get; } = ingredient;

    public string Category { get; } = category;

    public string UsedBy { get; } = usedBy;

    public ComponentGroup Group { get; } = group;

    public bool WithLine { get; } = withLine;

    /// <summary>The group it's in, by id.</summary>
    public int GroupId => Group.Id;
}

/// <summary>A group's heading on a Mixes form, "Main · 1,740 g", over its parts of the mix's lines, in the mix's order.</summary>
public sealed class MixGroupSection(ComponentGroup group, IEnumerable<MixLineRow> lines)
{
    public ComponentGroup Group { get; } = group;

    public ObservableCollection<MixLineRow> Lines { get; } = [.. lines];

    public string Title => string.Create(CultureInfo.CurrentCulture, $"{Group.Name} · {Lines.Sum(l => l.Grams):#,0.#} g");
}
