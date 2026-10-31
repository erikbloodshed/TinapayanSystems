using TinapayanPreweigh.ApplicationCore.Rms;

namespace TinapayanPreweigh.UI.ViewModels;

/// <summary>A mix on the Mixes list, under its role.</summary>
/// <param name="OwnerProduct">The product whose own mix it is; null for one any product can link.</param>
public sealed record MixRow(int Id, string Name, ListSection Role, decimal BatchWeight, string? OwnerProduct)
{
    public static MixRow Of(RmsMix mix) =>
        new(mix.Id, mix.Name, new ListSection(mix.RoleSortOrder, mix.Role), mix.BatchWeight, mix.OwnerProduct);
}
