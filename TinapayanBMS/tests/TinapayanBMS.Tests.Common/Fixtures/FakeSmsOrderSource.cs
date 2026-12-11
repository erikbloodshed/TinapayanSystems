using TinapayanBMS.ApplicationCore.Sms;

namespace TinapayanBMS.Tests.Common.Fixtures;

/// <summary>
/// TinapayanSMS's sales orders for a test, in memory, answering as its Sales Order API does: the orders changed after a
/// time, oldest change first, a page at a time. Set <see cref="Unavailable"/> to have every call fail as an SMS out of
/// reach does.
/// </summary>
public sealed class FakeSmsOrderSource : ISmsOrderSource
{
    public SmsStatus Status { get; set; } = new("TinapayanSMS", 1);

    public List<SmsOrder> Orders { get; } = [];

    /// <summary>The since of each call for orders, in turn.</summary>
    public List<DateTime?> AskedSince { get; } = [];

    /// <summary>The numbers of the orders asked for one at a time, in turn.</summary>
    public List<string> AskedFor { get; } = [];

    public SmsUnavailableException? Unavailable { get; set; }

    public Task<SmsStatus> GetStatusAsync(CancellationToken cancellationToken) =>
        Unavailable is { } unavailable ? Task.FromException<SmsStatus>(unavailable) : Task.FromResult(Status);

    public Task<SmsOrder?> GetOrderAsync(string number, CancellationToken cancellationToken)
    {
        if (Unavailable is { } unavailable)
        {
            return Task.FromException<SmsOrder?>(unavailable);
        }

        AskedFor.Add(number);
        return Task.FromResult(Orders.FirstOrDefault(o => o.Number == number));
    }

    public Task<SmsOrderPage> GetChangedSinceAsync(DateTime? since, int limit, CancellationToken cancellationToken)
    {
        if (Unavailable is { } unavailable)
        {
            return Task.FromException<SmsOrderPage>(unavailable);
        }

        AskedSince.Add(since);
        var changed = Orders.Where(o => since is null || o.ChangedAt > since).OrderBy(o => o.ChangedAt).ToList();
        var page = changed.Take(limit).ToList();
        return Task.FromResult(new SmsOrderPage(page, page.Count > 0 ? page[^1].ChangedAt : since, changed.Count > limit));
    }
}
