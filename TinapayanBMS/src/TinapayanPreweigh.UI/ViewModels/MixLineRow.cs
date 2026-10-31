using ReactiveUI;
using TinapayanPreweigh.Domain.Enums;

namespace TinapayanPreweigh.UI.ViewModels;

/// <summary>
/// One of a mix's lines on the Mixes screen, under the component group it's weighed into. <see cref="GroupId"/> is what the
/// line's group picker shows, which the user changes; <see cref="SavedGroupId"/> is the group it's in as saved.
/// </summary>
/// <param name="Category">Its RMS ingredient category; empty when RMS no longer lists the ingredient.</param>
/// <param name="From">Which assignment puts it in its group; null when none does (Unassigned).</param>
public sealed class MixLineRow(
    int ingredientId, string ingredient, string category, decimal grams, ListSection section, int? savedGroupId, AssignmentScope? from)
    : ReactiveObject
{
    public int IngredientId { get; } = ingredientId;

    public string Ingredient { get; } = ingredient;

    public string Category { get; } = category;

    /// <summary>In one batch.</summary>
    public decimal Grams { get; } = grams;

    public ListSection Section { get; } = section;

    public int? SavedGroupId { get; } = savedGroupId;

    public AssignmentScope? From { get; } = from;

    /// <summary>Where its group comes from, as the From column says it.</summary>
    public string FromText => From switch
    {
        AssignmentScope.MixLine => "This mix",
        AssignmentScope.Ingredient => "The ingredient",
        AssignmentScope.Category => "Its category",
        _ => "Nothing yet",
    };

    private int? _groupId = savedGroupId;
    public int? GroupId
    {
        get => _groupId;
        set => this.RaiseAndSetIfChanged(ref _groupId, value);
    }
}
