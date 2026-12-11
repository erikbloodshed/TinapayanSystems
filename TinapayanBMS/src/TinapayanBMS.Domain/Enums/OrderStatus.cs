namespace TinapayanBMS.Domain.Enums;

/// <summary>
/// Where an order is in SOP-PRD-001: received and being checked, waiting for the customer's answer to an alternative,
/// accepted, not accepted, replaced by a change made after acceptance, or released (its Batch Sheets back from the line).
/// </summary>
public enum OrderStatus
{
    Received,
    AwaitingAnswer,
    Accepted,
    NotAccepted,
    Replaced,
    Released,
}
