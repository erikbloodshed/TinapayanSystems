namespace TinapayanPreweigh.Domain.Entities;

/// <summary>An RMS mix (a sub-assembly with ingredients: a dough, a filling, …) and its lines, as the last sync copied it.</summary>
public sealed class RecipeMix
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public int RoleId { get; set; }

    public string RoleName { get; set; } = string.Empty;

    public int RoleSortOrder { get; set; }

    /// <summary>What a batch weighs: its lines' grams.</summary>
    public decimal BatchWeight { get; set; }

    /// <summary>The product whose own section it is; null for one kept on RMS's Sub-Assemblies screen.</summary>
    public string? OwnerProduct { get; set; }

    public List<RecipeMixLine> Lines { get; set; } = [];
}
