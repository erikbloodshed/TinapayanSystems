using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Interfaces;

/// <summary>A purchase with the grams received against each of its materials so far, from the receiving records' passed lines.</summary>
public sealed record PurchaseView(Purchase Purchase, IReadOnlyDictionary<int, decimal> Received)
{
    public decimal ReceivedOf(int materialId) => Received.GetValueOrDefault(materialId);

    /// <summary>Whether every line has come in full.</summary>
    public bool IsReceived => Purchase.Lines.All(l => ReceivedOf(l.RmsMaterialId) >= l.Grams);
}

/// <summary>The purchases (SOP-PRD-001, step 7, control C6): raised, approved, placed, and received against.</summary>
public interface IPurchaseRepository
{
    /// <summary>Every purchase with its lines and what's been received against it, newest first.</summary>
    Task<IReadOnlyList<PurchaseView>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Raises a purchase (PO-YYYY-####), signed by the P&amp;W Officer, its estimate its lines' costs; when it's for a
    /// requirement, the requirement's lines for its materials are marked with its number and the date it must arrive by.
    /// Returns its number.
    /// </summary>
    Task<string> RaiseAsync(Purchase purchase, CancellationToken cancellationToken);

    /// <summary>Upper Management approves or declines it, never whoever raised it; checked against its version.</summary>
    Task DecideAsync(int id, uint version, bool approved, string? reason, string decidedBy, DateTime at, CancellationToken cancellationToken);

    /// <summary>
    /// The P&amp;W Officer places an approved purchase at the price the supplier confirmed. A price above what was approved
    /// isn't placed: the purchase goes back to Upper Management at that price, and false is returned.
    /// </summary>
    Task<bool> PlaceAsync(int id, uint version, decimal confirmedCost, string orderedBy, DateTime at, CancellationToken cancellationToken);
}
