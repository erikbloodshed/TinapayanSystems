namespace TinapayanPreweigh.UI.ViewModels;

/// <summary>
/// A grid's group heading: a mix's role on the Mixes list, a component group on a mix's lines. The grid groups its rows by
/// it and sorts the headings by <see cref="Order"/>, not by their text, so the roles come in RMS's order and the groups in
/// theirs, Unassigned last; the heading shows <see cref="Title"/>.
/// </summary>
public sealed record ListSection(int Order, string Title) : IComparable<ListSection>, IComparable
{
    public int CompareTo(ListSection? other) => other is null ? 1
        : Order != other.Order ? Order.CompareTo(other.Order)
        : StringComparer.CurrentCultureIgnoreCase.Compare(Title, other.Title);

    public int CompareTo(object? obj) => CompareTo(obj as ListSection);

    public override string ToString() => Title;

    public static bool operator <(ListSection? left, ListSection? right) => Compare(left, right) < 0;

    public static bool operator <=(ListSection? left, ListSection? right) => Compare(left, right) <= 0;

    public static bool operator >(ListSection? left, ListSection? right) => Compare(left, right) > 0;

    public static bool operator >=(ListSection? left, ListSection? right) => Compare(left, right) >= 0;

    private static int Compare(ListSection? left, ListSection? right) => left is null ? (right is null ? 0 : -1) : left.CompareTo(right);
}
