namespace TinapayanMMS.UseCases.Settings;

/// <summary>A unit of measure as Settings lists and saves it.</summary>
public sealed record UnitOfMeasureDetail(int Id, string Name, string Abbreviation);

/// <summary>An item category as Settings lists and saves it, with its code format, if it has one.</summary>
public sealed record CategoryDetail(int Id, string Name, string? CodeFormat);

/// <summary>A location as Settings lists and saves it, with its sublocations in the order typed.</summary>
public sealed record LocationDetail(int Id, string Name, bool IsActive, IReadOnlyList<string> Sublocations);

/// <summary>Settings → Stores.</summary>
public sealed record StoresSettingsDetail(int NearExpiryDays);

/// <summary>A table's Save: the rows added and changed, and the ids of those removed, written in one go.</summary>
public sealed record LookupTableChanges<TItem>(IReadOnlyList<TItem> Added, IReadOnlyList<TItem> Updated, IReadOnlyList<int> Deleted)
    where TItem : class
{
    public bool IsEmpty => Added.Count == 0 && Updated.Count == 0 && Deleted.Count == 0;
}
