using System.Globalization;
using ReactiveUI;

namespace TinapayanPreweigh.UI.ViewModels;

/// <summary>
/// One group's part of one of a mix's lines on the Mixes screen: the whole line, or what of it is weighed into that group
/// when it's split between several. <see cref="GroupId"/> is what the row's group picker shows, which the user changes to
/// move the part; <see cref="SavedGroupId"/> is the group it's in as saved.
/// </summary>
/// <param name="Category">Its RMS ingredient category; empty when RMS no longer lists the ingredient.</param>
/// <param name="Grams">This part's grams in one batch.</param>
/// <param name="LineGrams">The whole line's grams in one batch, as RMS's recipe has it.</param>
/// <param name="IsSplit">Whether the line is split between groups, so this is only part of it.</param>
public sealed class MixLineRow(
    int ingredientId, string ingredient, string category, decimal grams, decimal lineGrams, bool isSplit, ListSection section, int savedGroupId)
    : ReactiveObject
{
    public int IngredientId { get; } = ingredientId;

    public string Ingredient { get; } = ingredient;

    public string Category { get; } = category;

    public decimal Grams { get; } = grams;

    public decimal LineGrams { get; } = lineGrams;

    public bool IsSplit { get; } = isSplit;

    /// <summary>"Part of 1,200 g" for a split line's part; empty for a whole line.</summary>
    public string SplitText => IsSplit ? string.Create(CultureInfo.CurrentCulture, $"Part of {LineGrams:#,0.#} g") : string.Empty;

    public ListSection Section { get; } = section;

    public int SavedGroupId { get; } = savedGroupId;

    private int _groupId = savedGroupId;
    public int GroupId
    {
        get => _groupId;
        set => this.RaiseAndSetIfChanged(ref _groupId, value);
    }
}
