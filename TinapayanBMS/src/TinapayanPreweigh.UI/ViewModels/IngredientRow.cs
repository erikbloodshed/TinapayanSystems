using ReactiveUI;
using TinapayanPreweigh.Domain.Enums;

namespace TinapayanPreweigh.UI.ViewModels;

/// <summary>
/// An RMS ingredient on the Groups screen. <see cref="OwnGroupId"/> is what its picker shows: a group of its own, or
/// <see cref="GroupOption.NoneId"/> to go where its category puts it; <see cref="SavedOwnGroupId"/> is that as saved.
/// <see cref="GoesIn"/> and <see cref="From"/> say where it ends up, in every mix that doesn't pick a group for it itself.
/// </summary>
public sealed class IngredientRow(
    int id, string name, int categoryId, string category, int savedOwnGroupId, string goesIn, AssignmentScope? from, int mixExceptions)
    : ReactiveObject
{
    public int Id { get; } = id;

    public string Name { get; } = name;

    public int CategoryId { get; } = categoryId;

    public string Category { get; } = category;

    public int SavedOwnGroupId { get; } = savedOwnGroupId;

    /// <summary>The group it's weighed into, or "Unassigned".</summary>
    public string GoesIn { get; } = goesIn;

    /// <summary>The ingredient's own assignment or its category's; null when neither puts it anywhere.</summary>
    public AssignmentScope? From { get; } = from;

    public string FromText => From switch
    {
        AssignmentScope.Ingredient => "The ingredient",
        AssignmentScope.Category => "Its category",
        _ => "Nothing yet",
    };

    public bool IsUnassigned => From is null;

    /// <summary>How many mixes pick a group of their own for it (on the Mixes screen); empty when none do.</summary>
    public string MixExceptionsText { get; } = mixExceptions switch
    {
        0 => string.Empty,
        1 => "1 mix",
        _ => $"{mixExceptions} mixes",
    };

    private int _ownGroupId = savedOwnGroupId;
    public int OwnGroupId
    {
        get => _ownGroupId;
        set => this.RaiseAndSetIfChanged(ref _ownGroupId, value);
    }
}
