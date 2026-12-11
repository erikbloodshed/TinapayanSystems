namespace TinapayanSMS.Domain.Enums;

/// <summary>
/// Where a sales order is: a Draft is still being entered and can change; a Confirmed order is fixed and offered to
/// TinapayanBMS's Order Register through the Sales Order API; Completed once it's handed over; Cancelled with a reason, from
/// Draft or Confirmed. A change to a confirmed order is a new order: the old one is cancelled.
/// </summary>
public enum SalesOrderStatus
{
    Draft,
    Confirmed,
    Completed,
    Cancelled,
}
