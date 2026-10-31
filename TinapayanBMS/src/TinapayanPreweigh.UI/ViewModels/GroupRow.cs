using System.Globalization;
using TinapayanPreweigh.Domain.Entities;

namespace TinapayanPreweigh.UI.ViewModels;

/// <summary>A component group on the Groups screen's list.</summary>
public sealed record GroupRow(int Id, string Name, int SortOrder, int? UseByHours)
{
    /// <summary>How long its packs keep: "12 hours", or "Keeps" when they don't run out.</summary>
    public string UseByText => UseByHours switch
    {
        null => "Keeps",
        1 => "1 hour",
        { } hours => string.Create(CultureInfo.CurrentCulture, $"{hours:#,0} hours"),
    };

    public static GroupRow Of(ComponentGroup group) => new(group.Id, group.Name, group.SortOrder, group.UseByHours);
}
