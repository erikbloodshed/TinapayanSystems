using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.ApplicationCore.Interfaces;

/// <summary>A raw material that's kept in stock: one of the recipe copy's purchased ingredients, with what it's bought in.</summary>
/// <param name="BuyUnit">"bag", or null when RMS gives none.</param>
/// <param name="GramsPerBuyUnit">25,000 for a 25 kg bag.</param>
/// <param name="BuyPrice">What one buy unit costs, at the brand price its cost comes from in RMS; null with no price.</param>
public sealed record StockMaterial(int Id, string Name, string Category, string? BuyUnit, decimal GramsPerBuyUnit, decimal? BuyPrice = null);

/// <summary>What's left of one lot of one material at one location: its stock card's balance.</summary>
public sealed record StockLot(int LocationId, string LocationName, StockStore Store, int MaterialId, string MaterialName, string Lot, DateOnly Expiry, decimal Grams);

/// <summary>A loss to post (SOP-PRD-001, section 7): a lot's grams spilled, damaged or thrown away, with why, initialled by QA.</summary>
public sealed record StockLoss(int LocationId, int MaterialId, string Lot, DateOnly Expiry, decimal Grams, string Reason, string By, string ConfirmedBy);

/// <summary>
/// A line of a Batch Sheet's kit recorded and not yet taken off pre-weigh's cards (step 14): the grams weighed (its actual,
/// or its target when none was typed) of one lot.
/// </summary>
public sealed record UsageLine(int PackLineId, int SheetId, string SheetNumber, string Kit, int MaterialId, string MaterialName, string? Lot, DateOnly? Expiry, decimal Grams);

/// <summary>
/// The stock: primary storage's locations and the pre-weigh department, their stock cards per material and lot, and what's
/// posted to them. Every post that takes stock out holds the stock's advisory lock for its transaction, so two PCs never
/// take the same grams.
/// </summary>
public interface IStockRepository
{
    Task<IReadOnlyList<StockLocation>> GetLocationsAsync(CancellationToken cancellationToken);

    /// <summary>Adds or renames a location, refused over a save since <paramref name="location"/>'s version was read.</summary>
    Task<int> SaveLocationAsync(StockLocation location, CancellationToken cancellationToken);

    /// <summary>Deletes a location with nothing ever posted to it; refused for pre-weigh and for one with stock cards.</summary>
    Task DeleteLocationAsync(int id, CancellationToken cancellationToken);

    /// <summary>The purchased ingredients of the recipe copy, by name.</summary>
    Task<IReadOnlyList<StockMaterial>> GetMaterialsAsync(CancellationToken cancellationToken);

    /// <summary>Every lot with grams left (or below none: a card short of what was taken), by material then earliest expiry.</summary>
    Task<IReadOnlyList<StockLot>> GetLotsAsync(CancellationToken cancellationToken);

    /// <summary>One material's stock card at one location: its lines in the order they were posted.</summary>
    Task<IReadOnlyList<StockMovement>> GetCardAsync(int materialId, int locationId, CancellationToken cancellationToken);

    /// <summary>
    /// Posts a delivery (control C7): numbers it RR-YYYY-####, and puts each line that passed the receiving check onto its
    /// location's stock cards, all in one transaction. Returns its number.
    /// </summary>
    Task<string> ReceiveAsync(StockReceipt receipt, CancellationToken cancellationToken);

    /// <summary>The latest receiving records, newest first, with their lines.</summary>
    Task<IReadOnlyList<StockReceipt>> GetReceiptsAsync(int count, CancellationToken cancellationToken);

    /// <summary>Posts a loss, refused when the lot hasn't that much left.</summary>
    Task RecordLossAsync(StockLoss loss, DateTime at, CancellationToken cancellationToken);

    /// <summary>The Stock Adjustment Requests, newest first.</summary>
    Task<IReadOnlyList<StockAdjustment>> GetAdjustmentsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Raises a Stock Adjustment Request for a lot whose count differs from its card (section 7), the card's balance taken as
    /// it is now; numbered SAR-YYYY-####, raised by the location's custodian. Returns its number.
    /// </summary>
    Task<string> RaiseAdjustmentAsync(StockLot lot, decimal countedGrams, string raisedBy, DateTime at, CancellationToken cancellationToken);

    /// <summary>The Production Planner's investigation: the cause found.</summary>
    Task InvestigateAdjustmentAsync(int id, uint version, string cause, string investigatedBy, DateTime at, CancellationToken cancellationToken);

    /// <summary>Upper Management's decision, never by whoever raised or investigated it.</summary>
    Task DecideAdjustmentAsync(int id, uint version, bool approved, string decidedBy, DateTime at, CancellationToken cancellationToken);

    /// <summary>The custodian posts an approved request: the difference goes onto the lot's card as an adjustment.</summary>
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
