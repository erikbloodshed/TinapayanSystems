using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.Domain.Entities;

/// <summary>
/// One order in the Order Register (SOP-PRD-001): a customer's Sales Order or a store's replenishment order, forwarded by
/// the Main Store, from its receipt through the checks to acceptance or "not accepted", and on to its release. Its lines
/// keep the product's name as entered, so a rename in RMS changes no order.
/// </summary>
public sealed class ProductionOrder
{
    public const int OrderNumberMaxLength = 40;
    public const int NameMaxLength = 100;
    public const int TextMaxLength = 500;

    public int Id { get; set; }

    public OrderKind Kind { get; set; }

    public int StoreId { get; set; }

    public Store? Store { get; set; }

    /// <summary>The store's own number for it, unique per store.</summary>
    public string OrderNumber { get; set; } = string.Empty;

    /// <summary>The customer's name, on a Sales Order.</summary>
    public string? CustomerName { get; set; }

    /// <summary>When it reached the Production Planner.</summary>
    public DateTime ReceivedAt { get; set; }

    /// <summary>The pickup or delivery date.</summary>
    public DateOnly NeededOn { get; set; }

    /// <summary>The pickup or delivery time; null when the day is all that's asked.</summary>
    public TimeOnly? NeededAt { get; set; }

    public Fulfillment Fulfillment { get; set; }

    public OrderStatus Status { get; set; }

    /// <summary>The alternative offered to the customer, while the answer is awaited and after.</summary>
    public string? AlternativeOffered { get; set; }

    /// <summary>Why it wasn't accepted.</summary>
    public string? NotAcceptedReason { get; set; }

    /// <summary>When it was accepted.</summary>
    public DateTime? AcceptedAt { get; set; }

    /// <summary>When it was closed as not accepted, replaced or released.</summary>
    public DateTime? ClosedAt { get; set; }

    public QaDecision QaDecision { get; set; }

    /// <summary>QA's conditions, with Accept with conditions: a later production time, a split delivery, chilled transport.</summary>
    public string? QaConditions { get; set; }

    /// <summary>Who in QA decided.</summary>
    public string? QaDecidedBy { get; set; }

    /// <summary>The accepted order this one changes; accepting this one replaces it.</summary>
    public int? ChangeOfOrderId { get; set; }

    /// <summary>The standing order that made it, if one did.</summary>
    public int? StandingOrderId { get; set; }

    public string? Notes { get; set; }

    public List<ProductionOrderLine> Lines { get; set; } = [];

    /// <summary>PostgreSQL's xmin (SavedVersionRules).</summary>
    public uint Version { get; set; }
}
