namespace TinapayanBMS.Domain.Enums;

/// <summary>What an order in the Order Register is (SOP-PRD-001, step 1).</summary>
public enum OrderKind
{
    /// <summary>A customer's order, taken by a store and forwarded by the Main Store.</summary>
    SalesOrder,

    /// <summary>A store's order of stock for its own shelves.</summary>
    Replenishment,
}
