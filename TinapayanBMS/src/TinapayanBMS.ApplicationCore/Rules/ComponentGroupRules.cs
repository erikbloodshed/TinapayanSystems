using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Rules;

/// <summary>What a component group may be: a name, and use-by hours that are none or a sensible number.</summary>
public static class ComponentGroupRules
{
    /// <summary>A year: anything longer was surely typed by mistake.</summary>
    public const int MaxUseByHours = 24 * 366;

    /// <summary>Trims the group's name and checks it and its use-by hours, refusing what isn't allowed.</summary>
    public static void EnsureValid(ComponentGroup group)
    {
        group.Name = group.Name.Trim();
        if (group.Name.Length == 0)
        {
            throw new BusinessRuleException("Give the group a name.");
        }

        if (group.Name.Length > ComponentGroup.NameMaxLength)
        {
            throw new BusinessRuleException($"Keep the group's name to {ComponentGroup.NameMaxLength} characters.");
        }

        if (group.UseByHours is < 1 or > MaxUseByHours)
        {
            throw new BusinessRuleException($"Use-by hours run from 1 to {MaxUseByHours}, or leave it empty for packs that keep.");
        }
    }
}
