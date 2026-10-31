using ReactiveUI;

namespace TinapayanPreweigh.UI.ViewModels;

/// <summary>
/// An RMS ingredient category on the Groups screen, with the group its ingredients go in unless one has its own.
/// <see cref="GroupId"/> is what its picker shows (<see cref="GroupOption.NoneId"/> for none), which the user changes;
/// <see cref="SavedGroupId"/> is the group as saved.
/// </summary>
/// <param name="Type">Ingredient, or Made for made ingredients.</param>
public sealed class CategoryRow(int id, string name, string type, int ingredientCount, int savedGroupId) : ReactiveObject
{
    public int Id { get; } = id;

    public string Name { get; } = name;

    public string Type { get; } = type;

    /// <summary>How many of RMS's ingredients are in it.</summary>
    public int IngredientCount { get; } = ingredientCount;

    public int SavedGroupId { get; } = savedGroupId;

    private int _groupId = savedGroupId;
    public int GroupId
    {
        get => _groupId;
        set => this.RaiseAndSetIfChanged(ref _groupId, value);
    }
}
