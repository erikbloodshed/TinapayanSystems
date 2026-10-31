namespace TinapayanPreweigh.UI.ViewModels;

/// <summary>
/// One choice in a group picker on the Groups screen: a group, or <see cref="NoneId"/> for "no group of its own". A null
/// id would be simpler to read, but a ComboBox doesn't find a null value among its items reliably, and group ids start at 1.
/// </summary>
public sealed record GroupOption(int Id, string Name)
{
    public const int NoneId = 0;
}
