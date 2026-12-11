namespace TinapayanBMS.ApplicationCore.Sms;

// Copies of TinapayanSMS's Sales Order API records (its SalesOrderApi/Contracts/SalesOrderContracts.cs), as JSON in
// camelCase. Only what TinapayanBMS reads is copied: a field SMS adds is copied here when it's needed.

/// <summary>What answered: TinapayanSMS, at version <paramref name="Version"/> of its records.</summary>
public sealed record SmsStatus(string App, int Version)
{
    /// <summary>The App TinapayanSMS answers with: anything else at the address is another app's API.</summary>
    public const string AppName = "TinapayanSMS";
}

/// <summary>What SMS said went wrong.</summary>
public sealed record SmsError(string Error);

/// <summary>A page of the orders changed since a time, oldest change first, and the time to ask from next.</summary>
public sealed record SmsOrderPage(IReadOnlyList<SmsOrder> Orders, DateTime? NextSince, bool HasMore);

/// <summary>A sales order as SMS gives it: Confirmed, Completed or Cancelled, never a draft.</summary>
public sealed record SmsOrder(
    string Number,
    string Status,
    DateOnly NeededOn,
    TimeOnly? NeededAt,
    string Fulfillment,
    string CustomerName,
    string? CustomerReference,
    string? Notes,
    DateTime? ConfirmedAt,
    string? CancelReason,
    DateTime ChangedAt,
    IReadOnlyList<SmsOrderLine> Lines);

/// <summary>A product of an order, and the TinapayanRMS product it's made as: null for one Production doesn't make.</summary>
public sealed record SmsOrderLine(string ProductCode, string ProductName, int? RmsProductId, decimal Quantity);
