namespace TinapayanSMS.SalesOrderApi.Contracts;

// The Sales Order API's records, as JSON in camelCase (System.Text.Json's web defaults). TinapayanBMS keeps copies of
// them (its ApplicationCore/Sms/SmsContracts.cs): a field added here is added there when it needs it. A field is never
// renamed or taken away within a version of the API (ApiStatus.Version).

/// <summary>What the API is: TinapayanSMS, at version <paramref name="Version"/> of its records.</summary>
/// <param name="AppVersion">TinapayanSMS's version, 1.0.&lt;commits&gt;, as setup installed it (added 2026-12-13): setup checks it before it keeps an install.</param>
public sealed record ApiStatus(string App, int Version, string AppVersion);

/// <summary>What went wrong, in words to show.</summary>
public sealed record ApiError(string Error);

/// <summary>
/// One page of the orders changed since a time: <paramref name="Orders"/>, oldest change first, and the time to ask from
/// next (<paramref name="NextSince"/>, the last order's), or the same time when nothing changed. <paramref name="HasMore"/>
/// says another page is waiting at once.
/// </summary>
public sealed record SalesOrderPage(IReadOnlyList<SalesOrderInfo> Orders, DateTime? NextSince, bool HasMore);

/// <summary>
/// A sales order as Production needs it: its number (the key to match it by), where it is (Confirmed, Completed or
/// Cancelled), for whom, when it's needed, how it goes, and what's in it. Its figures stay in TinapayanSMS but for the total.
/// </summary>
public sealed record SalesOrderInfo(
    int Id,
    string Number,
    string Status,
    DateOnly OrderDate,
    DateOnly NeededOn,
    TimeOnly? NeededAt,
    string Fulfillment,
    string? DeliveryAddress,
    int CustomerId,
    string CustomerName,
    string? CustomerReference,
    string? Notes,
    decimal TotalAmount,
    DateTime? ConfirmedAt,
    DateTime? CompletedAt,
    DateTime? CancelledAt,
    string? CancelReason,
    DateTime ChangedAt,
    IReadOnlyList<SalesOrderLineInfo> Lines);

/// <summary>
/// One product of an order: TinapayanSMS's own, and the TinapayanRMS product it's made as (<paramref name="RmsProductId"/>),
/// null for one Production doesn't make, such as a drink purchased in.
/// </summary>
public sealed record SalesOrderLineInfo(int ProductId, string ProductCode, string ProductName, string Unit, int? RmsProductId, decimal Quantity);

/// <summary>A product TinapayanSMS sells, and the TinapayanRMS product it's made as.</summary>
public sealed record ProductInfo(int Id, string Code, string Name, string? Category, string Unit, int? RmsProductId, bool IsActive);
