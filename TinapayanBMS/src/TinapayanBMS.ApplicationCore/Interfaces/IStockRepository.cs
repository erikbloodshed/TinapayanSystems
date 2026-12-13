using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Interfaces;

/// <summary>A raw material that's kept in stock: one of the recipe copy's purchased ingredients.</summary>
public sealed record StockMaterial(int Id, string Name, string Category);

/// <summary>What's left of one lot of one material at pre-weigh: its stock card's balance.</summary>
public sealed record StockLot(int MaterialId, string MaterialName, string Lot, DateOnly Expiry, decimal Grams);

/// <summary>A loss to post (SOP-PRD-001, section 7): a lot's grams spilled, damaged or thrown away, with why, initialled by QA.</summary>
public sealed record StockLoss(int MaterialId, string Lot, DateOnly Expiry, decimal Grams, string Reason, string By, string ConfirmedBy);

/// <summary>
/// A line of a Batch Sheet's kit recorded and not yet taken off pre-weigh's cards (step 14): the grams weighed (its actual,
/// or its target when none was typed) of one lot.
/// </summary>
public sealed record UsageLine(int PackLineId, int SheetId, string SheetNumber, string Kit, int MaterialId, string MaterialName, string? Lot, DateOnly? Expiry, decimal Grams);

/// <summary>
/// The pre-weigh department's stock: its cards per material and lot, and what's posted to them. The warehouse's is
/// TinapayanMMS's (IMmsWarehouse). Every post that takes stock out holds the stock's advisory lock for its transaction, so two PCs never
/// take the same grams.
/// </summary>
public interface IStockRepository
{
    /// <summary>The purchased ingredients of the recipe copy, by name.</summary>
    Task<IReadOnlyList<StockMaterial>> GetMaterialsAsync(CancellationToken cancellationToken);

    /// <summary>Every lot with grams left (or below none: a card short of what was taken), by material then earliest expiry.</summary>
    Task<IReadOnlyList<StockLot>> GetLotsAsync(CancellationToken cancellationToken);

    /// <summary>One material's stock card: its lines in the order they were posted.</summary>
    Task<IReadOnlyList<StockMovement>> GetCardAsync(int materialId, CancellationToken cancellationToken);

    /// <summary>Posts a loss, refused when the lot hasn't that much left.</summary>
    Task RecordLossAsync(StockLoss loss, DateTime at, CancellationToken cancellationToken);

    /// <summary>The Stock Adjustment Requests, newest first.</summary>
    Task<IReadOnlyList<StockAdjustment>> GetAdjustmentsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Raises a Stock Adjustment Request for a lot whose count differs from its card (section 7), the card's balance taken as
    /// it is now, which is none for a lot no card has yet (the first count of what's on the shelf); numbered SAR-YYYY-####,
    /// raised by a Storekeeper. Returns its number.
    /// </summary>
    Task<string> RaiseAdjustmentAsync(StockLot lot, decimal countedGrams, string raisedBy, DateTime at, CancellationToken cancellationToken);

    /// <summary>The Production Planner's investigation: the cause found.</summary>
    Task InvestigateAdjustmentAsync(int id, uint version, string cause, string investigatedBy, DateTime at, CancellationToken cancellationToken);

    /// <summary>Upper Management's decision, never by whoever raised or investigated it.</summary>
    Task DecideAdjustmentAsync(int id, uint version, bool approved, string decidedBy, DateTime at, CancellationToken cancellationToken);

    /// <summary>A Storekeeper posts an approved request: the difference goes onto the lot's card as an adjustment.</summary>
    Task PostAdjustmentAsync(int id, uint version, string postedBy, DateTime at, CancellationToken cancellationToken);

    /// <summary>
    /// The recorded kits' lines of purchased ingredients not yet taken off pre-weigh's cards, by sheet. A made ingredient's
    /// line has no card of its own: its sheet's lines are what it's made of.
    /// </summary>
    Task<IReadOnlyList<UsageLine>> GetUsageToPostAsync(CancellationToken cancellationToken);

    /// <summary>
    /// A Storekeeper posts what a Batch Sheet's kits used (step 14): each line's grams off its lot's pre-weigh card, once
    /// each, all or none, refused when a lot isn't on the card or hasn't the grams.
    /// </summary>
    Task PostUsageAsync(int sheetId, string postedBy, DateTime at, CancellationToken cancellationToken);
}
