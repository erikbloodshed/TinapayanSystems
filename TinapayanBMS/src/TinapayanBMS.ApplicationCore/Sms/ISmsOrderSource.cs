namespace TinapayanBMS.ApplicationCore.Sms;

/// <summary>
/// TinapayanSMS's Sales Order API, which TinapayanBMS takes sales orders from (SmsOrderImport). A call that can't reach it
/// throws SmsUnavailableException; one SMS refuses throws a BusinessRuleException with SMS's own words.
/// </summary>
public interface ISmsOrderSource
{
    /// <summary>What answered, which must be TinapayanSMS: another app at the address throws SmsUnavailableException.</summary>
    Task<SmsStatus> GetStatusAsync(CancellationToken cancellationToken);

    /// <summary>The order numbered <paramref name="number"/> as it stands now, or null when SMS has none confirmed by it.</summary>
    Task<SmsOrder?> GetOrderAsync(string number, CancellationToken cancellationToken);

    /// <summary>The orders changed after <paramref name="since"/> (every one when null), at most <paramref name="limit"/>.</summary>
    Task<SmsOrderPage> GetChangedSinceAsync(DateTime? since, int limit, CancellationToken cancellationToken);
}
