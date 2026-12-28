using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Changes;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Saving;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.UseCases.MaterialTransfers;

/// <summary>The Material Transfers screen's reads, with Material Transfers' View right.</summary>
public interface IMaterialTransferQueries
{
    Task<IReadOnlyList<MaterialTransferSummary>> ListAsync(CancellationToken cancellationToken);

    Task<MaterialTransferDetail> GetAsync(int id, CancellationToken cancellationToken);

    Task<MaterialTransferChoices> GetChoicesAsync(CancellationToken cancellationToken);
}

/// <summary>
/// A material transfer's steps (docs/adr/0050), with Material Transfers' Edit right: Save keeps it as a draft and moves no
/// stock; Transfer deducts its lines from stock and locks it; Reopen unlocks it, and the next Transfer moves only what changed.
/// </summary>
public interface IMaterialTransferEditor
{
    /// <summary>Saves it as typed, a draft; its id. A new one is numbered MT-YYYY-####, by its date's year.</summary>
    Task<int> SaveAsync(MaterialTransferSaveRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Saves it, then takes out of stock what each line says less what it took before, puts back what a line taken off took,
    /// and locks it; its id. A line with no cost yet takes what its item costs now (docs/adr/0061).
    /// </summary>
    Task<int> TransferAsync(MaterialTransferSaveRequest request, CancellationToken cancellationToken);

    /// <summary>Unlocks a transferred one: a draft again, its stock as it is until the next Transfer.</summary>
    Task ReopenAsync(MaterialTransferStep step, CancellationToken cancellationToken);

    /// <summary>Deletes one that has never moved stock. Its number isn't used again.</summary>
    Task DeleteAsync(MaterialTransferStep step, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IMaterialTransferQueries"/>
internal sealed class MaterialTransferQueries(
    IMaterialTransferRepository transfers, IItemRepository items, IUnitOfMeasureRepository units, ILocationRepository locations,
    IDepartmentRepository departments, IStockReads stock, IStoresSettingsRepository settings, IUserRepository users, ICurrentUser current)
    : IMaterialTransferQueries
{
    public const string GoneText = "That material transfer isn't there any more. It may have been deleted on another PC.";

    public async Task<IReadOnlyList<MaterialTransferSummary>> ListAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.MaterialTransfers);
        var names = (await departments.GetAllAsync(cancellationToken)).ToDictionary(d => d.Id, d => d.Name);
        return [.. (await transfers.ListAsync(cancellationToken)).Select(t => new MaterialTransferSummary(
            t.Id, t.Number, t.Status, t.TransferredOn, t.DepartmentId, names.GetValueOrDefault(t.DepartmentId, "?"), t.SlipNumber,
            t.Lines.Any(SettledLines.Waits), t.UpdatedAt))];
    }

    public async Task<MaterialTransferDetail> GetAsync(int id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.MaterialTransfers);
        var found = await transfers.FindAsync(id, cancellationToken) ?? throw new BusinessRuleException(GoneText);
        var createdBy = (await users.FindAsync(found.CreatedByUserId, cancellationToken))?.FullName;
        return MaterialTransferMapping.Detail(found, createdBy);
    }

    public async Task<MaterialTransferChoices> GetChoicesAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.MaterialTransfers);
        var stores = await settings.GetAsync(cancellationToken);
        return new(
            [.. (await items.ListAsync(cancellationToken)).Select(ReceivingItems.ChoiceOf)],
            [.. (await units.GetAllAsync(cancellationToken)).Select(u => new UnitOfMeasureDetail(u.Id, u.Name, u.Abbreviation))],
            [.. (await locations.GetAllAsync(cancellationToken)).Select(LocationDetails.Of)],
            [.. (await departments.GetAllAsync(cancellationToken)).Select(d => new DepartmentDetail(d.Id, d.Name, d.IsActive))],
            [.. (await stock.AllStockAsync(cancellationToken)).Select(s => new PlaceStock(s.ItemId, s.LocationId, s.Location, s.Sublocation, s.Quantity))],
            ReceivingFields.Of(stores),
            stores.AllowsNegativeStock,
            await ItemCosts.OfAsync(items, cancellationToken));
    }
}

/// <inheritdoc cref="IMaterialTransferEditor"/>
internal sealed class MaterialTransferEditor(
    IUnitOfWork unitOfWork, IMaterialTransferRepository transfers, IStockReturnRepository returns, IItemRepository items, IDepartmentRepository departments,
    ILocationRepository locations, IStockPoster stock, IFormNumberSource numbers, ICurrentUser current, IChangeFeed changes, SaveOnce once)
    : IMaterialTransferEditor
{
    private const string CorrectedText = "Corrected on its material transfer";

    public async Task<int> SaveAsync(MaterialTransferSaveRequest request, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.MaterialTransfers);
        var id = await OnceAsync(MaterialTransferStatus.Draft, request, async () => (await PrepareAsync(request, user.Id, cancellationToken)).Id, cancellationToken);
        changes.Published(ChangeArea.MaterialTransfers, id);
        return id;
    }

    public async Task<int> TransferAsync(MaterialTransferSaveRequest request, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.MaterialTransfers);
        IReadOnlyList<int> moved = [];
        var id = await OnceAsync(
            MaterialTransferStatus.Transferred, request,
            async () =>
            {
                var transfer = await PrepareAsync(request, user.Id, cancellationToken);
                moved = await SettleAsync(transfer, user.Id, cancellationToken);
                return transfer.Id;
            },
            cancellationToken);
        changes.Published(ChangeArea.MaterialTransfers, id);
        if (moved.Count > 0)
        {
            changes.Published(ChangeArea.Stock, 0);
            foreach (var itemId in moved)
            {
                changes.Published(ChangeArea.Items, itemId);
            }
        }

        return id;
    }

    // A new one is made once, however often its save is sent (docs/adr/0054).
    private Task<int> OnceAsync(MaterialTransferStatus left, MaterialTransferSaveRequest request, Func<Task<int>> save, CancellationToken cancellationToken) =>
        once.RunAsync(
            request.SaveKey, left, request, TransfersWireJson.Default.MaterialTransferSaveRequest, async id => (await transfers.FindAsync(id, cancellationToken))?.Status,
            save, cancellationToken);

    public async Task ReopenAsync(MaterialTransferStep step, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(step);
        AccessRules.EnsureCanEdit(current.User, AccessArea.MaterialTransfers);
        await unitOfWork.RunAsync(
            async () =>
            {
                var found = await LockedAsync(step.Id, step.OpenedSavedAt, cancellationToken);
                if (!MaterialTransferRules.CanReopen(found.Status))
                {
                    throw new BusinessRuleException($"{found.Number} is {MaterialTransferRules.Words(found.Status)}, not transferred.");
                }

                found.Status = MaterialTransferStatus.Draft;
                await transfers.SaveAsync(found, cancellationToken);
                return true;
            },
            cancellationToken);
        changes.Published(ChangeArea.MaterialTransfers, step.Id);
    }

    public async Task DeleteAsync(MaterialTransferStep step, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(step);
        AccessRules.EnsureCanEdit(current.User, AccessArea.MaterialTransfers);
        await unitOfWork.RunAsync(
            async () =>
            {
                var found = await LockedAsync(step.Id, step.OpenedSavedAt, cancellationToken);
                if (found.Lines.Any(SettledLines.WasSettled))
                {
                    throw new BusinessRuleException(
                        $"{found.Number} has moved stock, so it's kept. To undo it, reopen it, take its lines off and Transfer.");
                }

                await transfers.DeleteAsync(found.Id, cancellationToken);
                return true;
            },
            cancellationToken);
        changes.Published(ChangeArea.MaterialTransfers, step.Id);
    }

    // The transfer, its row held until the transaction ends, as the form opened it.
    private async Task<MaterialTransfer> LockedAsync(int id, DateTime? openedSavedAt, CancellationToken cancellationToken)
    {
        await transfers.LockAsync(id, cancellationToken);
        var found = await transfers.FindAsync(id, cancellationToken) ?? throw new BusinessRuleException(MaterialTransferQueries.GoneText);
        SavedVersionRules.EnsureNotSavedSince(found.Number, found.UpdatedAt, openedSavedAt);
        return found;
    }

    // The transfer as typed, over the draft saved: a new one numbered; a saved one's lines keep what they last moved, and a
    // line taken off that moved stock is kept, removed, for Transfer to put back.
    private async Task<MaterialTransfer> PrepareAsync(MaterialTransferSaveRequest request, int userId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var typed = MaterialTransferMapping.Entity(request.Transfer);
        if (typed.Id == 0)
        {
            (typed.Status, typed.CreatedByUserId) = (MaterialTransferStatus.Draft, userId);
            await EnsureDepartmentAsync(typed.DepartmentId, null, cancellationToken);
            await EnsureLocationAsync(typed.LocationId, null, cancellationToken);
            MaterialTransferRules.Normalize(typed, await ReceivingItems.OfAsync(items, typed.Lines.Select(l => l.ItemId), cancellationToken));
            typed.Number = await numbers.TakeNumberAsync(FormNumbers.MaterialTransfers, typed.TransferredOn.Year, cancellationToken);
            await transfers.SaveAsync(typed, cancellationToken);
            return typed;
        }

        var stored = await LockedAsync(typed.Id, request.OpenedSavedAt, cancellationToken);
        if (!MaterialTransferRules.CanEdit(stored.Status))
        {
            throw new BusinessRuleException($"{stored.Number} is transferred, so it doesn't change: reopen it first.");
        }

        if (typed.DepartmentId != stored.DepartmentId && stored.Lines.Any(SettledLines.WasSettled))
        {
            throw new BusinessRuleException($"{stored.Number}'s materials went to its department, so the department stays.");
        }

        var saved = stored.Lines.ToDictionary(l => l.Id);
        foreach (var line in typed.Lines)
        {
            if (saved.TryGetValue(line.Id, out var was))
            {
                (line.SettledItemId, line.SettledStandardQuantity, line.SettledLocationId, line.SettledSublocation, line.SettledBringsStock) =
                    (was.SettledItemId, was.SettledStandardQuantity, was.SettledLocationId, was.SettledSublocation, was.SettledBringsStock);
                (line.SettledUnitCost, line.SettledCostFactor) = (was.SettledUnitCost, was.SettledCostFactor);
            }
            else
            {
                line.Id = 0;
            }
        }

        var kept = typed.Lines.Where(l => l.Id != 0).Select(l => l.Id).ToHashSet();
        foreach (var gone in stored.Lines.Where(l => !kept.Contains(l.Id) && SettledLines.WasSettled(l)))
        {
            gone.Removed = true;
            typed.Lines.Add(gone);
        }

        (typed.Number, typed.Status, typed.CreatedByUserId) = (stored.Number, stored.Status, stored.CreatedByUserId);
        await EnsureDepartmentAsync(typed.DepartmentId, stored.DepartmentId, cancellationToken);
        await EnsureLocationAsync(typed.LocationId, stored.LocationId, cancellationToken);
        MaterialTransferRules.Normalize(
            typed, await ReceivingItems.OfAsync(items, typed.Lines.Select(l => l.ItemId), cancellationToken), saved);
        await transfers.SaveAsync(typed, cancellationToken);
        return typed;
    }

    // Brings the transfer's stock up to what its lines say, and locks it; the items whose stock moved.
    private async Task<IReadOnlyList<int>> SettleAsync(MaterialTransfer transfer, int userId, CancellationToken cancellationToken)
    {
        if (transfer.Lines.Count == 0)
        {
            throw new BusinessRuleException("Type what's transferred first: an item, how much and where from.");
        }

        var against = await returns.AgainstAsync(ReturnDirection.ToStorage, [.. transfer.Lines.Where(l => l.Id != 0).Select(l => l.Id)], cancellationToken);
        MaterialTransferRules.EnsureReturnsKept(transfer.Lines, against);
        var postings = SettledLines.Plan(transfer.Lines).Select(m => Posting(transfer, m)).ToList();
        if (postings.Count > 0)
        {
            // What comes back to a place first, then what leaves one: a line moved between two places never asks for stock
            // this same Transfer puts back.
            await stock.PostAsync([.. postings.Where(p => p.To is not null), .. postings.Where(p => p.To is null)], userId, cancellationToken);
        }

        transfer.Lines.RemoveAll(l => l.Removed);
        await CostAsync(transfer.Lines, cancellationToken);
        foreach (var line in transfer.Lines)
        {
            SettledLines.Settle(line);
        }

        // One whose every line was taken off has nothing left of it in stock: a draft again, which can be deleted.
        transfer.Status = transfer.Lines.Count > 0 ? MaterialTransferStatus.Transferred : MaterialTransferStatus.Draft;
        await transfers.SaveAsync(transfer, cancellationToken);
        return [.. postings.Select(p => p.ItemId).Distinct()];
    }

    // What each line costs as it leaves (docs/adr/0061), before it's settled: one that has a cost of the item it last moved keeps
    // it, however often it's transferred again.
    private async Task CostAsync(IReadOnlyList<IssuedLine> lines, CancellationToken cancellationToken)
    {
        var uncosted = lines.Where(l => l.SettledUnitCost is null || l.SettledItemId != l.ItemId).ToList();
        if (uncosted.Count == 0)
        {
            return;
        }

        var costs = (await ItemCosts.OfAsync(items, cancellationToken)).ToDictionary(c => c.ItemId);
        foreach (var line in uncosted)
        {
            var cost = costs.GetValueOrDefault(line.ItemId);
            (line.SettledUnitCost, line.SettledCostFactor) = (cost?.Price, cost?.Factor);
        }
    }

    // Materials leaving for the department, or a correction putting back what a line took.
    private static StockPosting Posting(MaterialTransfer transfer, SettleMove move) => new(
        StockMovementType.Release, move.ItemId, move.Quantity, move.Forward ? move.Place : null, move.Forward ? null : move.Place,
        FormNumbers.MaterialTransfers, transfer.Id, transfer.Number, transfer.DepartmentId, move.Forward ? null : CorrectedText);

    // The department the materials go to: one of the list, and in use, unless it's the one the transfer already names.
    private async Task EnsureDepartmentAsync(int departmentId, int? storedId, CancellationToken cancellationToken)
    {
        var department = (await departments.GetAllAsync(cancellationToken)).FirstOrDefault(d => d.Id == departmentId)
            ?? throw new BusinessRuleException("That department isn't there any more. It may have been deleted on another PC: select another.");
        if (!department.IsActive && departmentId != storedId)
        {
            throw new BusinessRuleException($"{department.Name} is out of use (Settings → Departments): select another.");
        }
    }

    private async Task EnsureLocationAsync(int locationId, int? storedId, CancellationToken cancellationToken)
    {
        if (locationId != storedId && !(await locations.GetAllAsync(cancellationToken)).Any(l => l.Id == locationId && l.IsActive))
        {
            throw new BusinessRuleException("That location isn't in use any more. Select another to take the materials from.");
        }
    }
}
