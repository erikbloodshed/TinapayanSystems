using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Rules;

/// <summary>What a store may be: a name that fits.</summary>
public static class StoreRules
{
    /// <summary>Trims the store's name and refuses one that's empty or too long.</summary>
    public static void EnsureValid(Store store)
    {
        store.Name = store.Name.Trim();
        if (store.Name.Length == 0)
        {
            throw new BusinessRuleException("Give the store a name.");
        }

        if (store.Name.Length > Store.NameMaxLength)
        {
            throw new BusinessRuleException($"Keep the store's name to {Store.NameMaxLength} characters.");
        }
    }
}
