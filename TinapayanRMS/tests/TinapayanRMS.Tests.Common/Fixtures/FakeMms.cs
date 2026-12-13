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

    /// <summary>What the next answer waits for, as when MMS is slow; null while it answers at once.</summary>
    public Task? Waits { get; set; }

    /// <summary>What happens to it once an answer is given: it goes off, say.</summary>
    public Action<int>? AfterAnswer { get; set; }

    public Task<MmsStatus> GetStatusAsync(CancellationToken cancellationToken) =>
        Trouble is { } trouble ? Task.FromException<MmsStatus>(trouble) : Task.FromResult(new MmsStatus(MmsStatus.AppName, "1.0.99"));

    public async Task<IReadOnlyList<MmsItem>> GetItemsAsync(CancellationToken cancellationToken)
    {
        TimesAsked++;
        var (wait, trouble) = (Waits, Trouble);
        Waits = null;
        if (wait is not null)
        {
            await wait;
        }

        if (trouble is not null)
        {
            throw trouble;
        }

        IReadOnlyList<MmsItem> items = [.. Items];
        AfterAnswer?.Invoke(TimesAsked);
        return items;
    }

    /// <summary>An item sold by Mill, VAT-registered at 12%, in a pack of so many of its units: its price is before VAT.</summary>
    public void Sells(int id, string name, decimal? price, string unit = "kg", string pack = "bag", decimal packFactor = 25m, MmsMeasure? weighs = null, MmsMeasure? measures = null)
    {
        Items.RemoveAll(i => i.Id == id);
        Items.Add(new(id, $"C{id}", name, null, unit, [new(Mill, "Mill", null, pack, packFactor, price, 12m, new DateOnly(2026, 12, 12))], weighs, measures));
    }
}
