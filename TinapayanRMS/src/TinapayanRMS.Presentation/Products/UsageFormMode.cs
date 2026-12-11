namespace TinapayanRMS.Presentation.Products;

/// <summary>
/// Where the sub-recipe being added comes from, picked on Add Sub-Recipe's drop-down
/// (RecipeStructure) and carried by AddUsageCommand. New is the default, which is what a
/// parameterless Execute() passes.
/// </summary>
public enum UsageFormMode
{
    /// <summary>A new sub-recipe, kept on the Sub-Recipes screen once saved, and linked.</summary>
    New,

    /// <summary>An existing sub-recipe, used as it is and following its changes.</summary>
    Link,

    /// <summary>A new sub-recipe starting from an existing one's role and lines; nothing connects the two afterward.</summary>
    Copy,
}
