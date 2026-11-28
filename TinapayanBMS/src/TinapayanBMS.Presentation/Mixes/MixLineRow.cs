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

/// <summary>A group's heading on a Mixes form, "Main · 1,740 g", over its parts of the mix's lines, in the mix's order.</summary>
public sealed class MixGroupSection(ComponentGroup group, IEnumerable<MixLineRow> lines)
{
    public ComponentGroup Group { get; } = group;

    public ObservableCollection<MixLineRow> Lines { get; } = [.. lines];

    public string Title => string.Create(CultureInfo.CurrentCulture, $"{Group.Name} · {Lines.Sum(l => l.Grams):#,0.#} g");
}
