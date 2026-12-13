using TinapayanRMS.ApplicationCore.Mms;

namespace TinapayanRMS.Tests.Common.Fixtures;

/// <summary>TinapayanMMS's price list, in memory: the items a test gives it, and what every call fails with when it's off.</summary>
public sealed class FakeMms : IMmsPriceSource
{
    public const int Mill = 70;
    public const int Market = 71;

    public bool IsOn { get; set; } = true;

    /// <summary>What every call fails with; null while it answers.</summary>
    public Exception? Trouble { get; set; }

    public List<MmsItem> Items { get; } = [];

    public int TimesAsked { get; private set; }

    public Task<MmsStatus> GetStatusAsync(CancellationToken cancellationToken) =>
        Trouble is { } trouble ? Task.FromException<MmsStatus>(trouble) : Task.FromResult(new MmsStatus(MmsStatus.AppName, "1.0.99"));

    public Task<IReadOnlyList<MmsItem>> GetItemsAsync(CancellationToken cancellationToken)
    {
        TimesAsked++;
        return Trouble is { } trouble ? Task.FromException<IReadOnlyList<MmsItem>>(trouble) : Task.FromResult<IReadOnlyList<MmsItem>>([.. Items]);
    }

    /// <summary>An item sold by Mill, VAT-registered at 12%, in a pack of so many of its units: its price is before VAT.</summary>
    public void Sells(int id, string name, decimal? price, string unit = "kg", string pack = "bag", decimal packFactor = 25m)
    {
        Items.RemoveAll(i => i.Id == id);
        Items.Add(new(id, $"C{id}", name, null, unit, [new(Mill, "Mill", null, pack, packFactor, price, 12m, new DateOnly(2026, 12, 12))]));
    }
}
