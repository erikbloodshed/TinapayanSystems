using TinapayanPreweigh.Domain.Enums;

namespace TinapayanPreweigh.Domain.Entities;

/// <summary>
/// Puts an RMS ingredient category, an ingredient, or one ingredient of one mix in a component group. The RMS ids are
/// TinapayanRMS's (its Recipe API's), which this database can't hold a foreign key to; CachedName keeps what it was called
/// when it was assigned, for when RMS no longer has it.
/// </summary>
public sealed class GroupAssignment
{
    public int Id { get; set; }

    public AssignmentScope Scope { get; set; }

    /// <summary>Set for <see cref="AssignmentScope.Category"/> only.</summary>
    public int? RmsCategoryId { get; set; }

    /// <summary>Set for <see cref="AssignmentScope.Ingredient"/> and <see cref="AssignmentScope.MixLine"/>.</summary>
    public int? RmsIngredientId { get; set; }

    /// <summary>Set for <see cref="AssignmentScope.MixLine"/> only: the mix (RMS sub-assembly) the line is in.</summary>
    public int? RmsSubAssemblyId { get; set; }

    public int GroupId { get; set; }

    public ComponentGroup? Group { get; set; }

    /// <summary>The category's, ingredient's, or "mix: ingredient" name when it was assigned.</summary>
    public string CachedName { get; set; } = string.Empty;
}
