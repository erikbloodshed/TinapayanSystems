namespace TinapayanRMS.Domain.Entities;

/// <summary>
/// A kit a batch's ingredients are weighed out into ahead of mixing: Main, Dry, Wet, or any the shop adds in Settings →
/// Kits. Each recipe line names the kit it goes in (SubRecipeLine, UsageAddInLine and UsageSectionLine's KitId); a line
/// that names none goes in the batch's own kit, called after its sub-recipe, so a filling or a topping is a kit of its own
/// with nothing set up (BatchRules). Main, Dry and Wet are added once, to a database that has none (KitsUpgrade); all three
/// can be renamed or deleted.
/// </summary>
public sealed class Kit
{
    public int Id { get; set; }

    /// <summary>Unique, in any case.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The order the kits come in, in a batch and in Settings, from 1.</summary>
    public int SortOrder { get; set; }
}
