namespace TinapayanPreweigh.Domain.Enums;

/// <summary>
/// What a group assignment covers. A mix line's own assignment wins over its ingredient's, and an ingredient's over its
/// category's (GroupResolver.Resolve).
/// </summary>
public enum AssignmentScope
{
    /// <summary>Every ingredient in an RMS ingredient category, such as Flour.</summary>
    Category,

    /// <summary>One RMS ingredient, wherever it's used.</summary>
    Ingredient,

    /// <summary>One ingredient in one RMS mix (sub-assembly) only: sugar in a syrup, say, apart from sugar in a dough.</summary>
    MixLine,
}
