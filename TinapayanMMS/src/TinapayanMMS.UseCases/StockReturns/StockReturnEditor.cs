using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Changes;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Saving;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.UseCases.StockReturns;

/// <summary>The Returns screen's reads, with Returns' View right.</summary>
public interface IStockReturnQueries
{
    Task<IReadOnlyList<StockReturnSummary>> ListAsync(CancellationToken cancellationToken);

    Task<StockReturnDetail> GetAsync(int id, CancellationToken cancellationToken);

    Task<StockReturnChoices> GetChoicesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// What a return can take back: to the supplier <paramref name="partyId"/>, what came in on its orders; to storage from
    /// the department <paramref name="partyId"/>, what its transfers took.
    /// </summary>
    Task<IReadOnlyList<ReturnSourceLine>> SourcesAsync(ReturnDirection direction, int partyId, CancellationToken cancellationToken);
}

/// <summary>
/// A return's steps (docs/adr/0050), with Returns' Edit right: Save keeps it as a draft and moves no stock; Return settles
/// its lines with stock (out to the supplier, or back into storage) and locks it; Reopen unlocks it, and the next Return
/// moves only what changed.
/// </summary>
public interface IStockReturnEditor
{
    /// <summary>Saves it as typed, a draft; its id. A new one is numbered RTN-YYYY-####, by its date's year.</summary>
    Task<int> SaveAsync(StockReturnSaveRequest request, CancellationToken cancellationToken);

    /// <summary>Saves it, then moves what each line says less what it moved before, reverses a line taken off, and locks it; its id.</summary>
    Task<int> ReturnAsync(StockReturnSaveRequest request, CancellationToken cancellationToken);

    /// <summary>Unlocks a returned one: a draft again, its stock as it is until the next Return.</summary>
    Task ReopenAsync(StockReturnStep step, CancellationToken cancellationToken);

    /// <summary>Deletes one that has never moved stock. Its number isn't used again.</summary>
    Task DeleteAsync(StockReturnStep step, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IStockReturnQueries"/>
internal sealed class StockReturnQueries(
    IStockReturnRepository returns, IItemRepository items, IUnitOfMeasureRepository units, ILocationRepository locations, ISupplierRepository suppliers,
    IDepartmentRepository departments, IStoresSettingsRepository settings, IUserRepository users, ICurrentUser current) : IStockReturnQueries
{
    public const string GoneText = "That return no longer exists. It may have been deleted on another computer.";

    public async Task<IReadOnlyList<StockReturnSummary>> ListAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Returns);
        var supplierNames = (await suppliers.ListAsync(cancellationToken)).ToDictionary(s => s.Id, s => s.Name);
        var departmentNames = (await departments.GetAllAsync(cancellationToken)).ToDictionary(d => d.Id, d => d.Name);
        return [.. (await returns.ListAsync(cancellationToken)).Select(r => new StockReturnSummary(
            r.Id, r.Number, r.Direction, r.Status, r.ReturnedOn,
            r.SupplierId is { } supplier ? supplierNames.GetValueOrDefault(supplier, "?") : departmentNames.GetValueOrDefault(r.DepartmentId ?? 0, "?"),
            r.Reference, r.Lines.Any(SettledLines.Waits), r.UpdatedAt))];
    }

    public async Task<StockReturnDetail> GetAsync(int id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Returns);
        var found = await returns.FindAsync(id, cancellationToken) ?? throw new BusinessRuleException(GoneText);
        var createdBy = (await users.FindAsync(found.CreatedByUserId, cancellationToken))?.FullName;
        return StockReturnMapping.Detail(found, createdBy);
    }

    public async Task<StockReturnChoices> GetChoicesAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Returns);
        return new(
            [.. (await items.ListAsync(cancellationToken)).Select(ReceivingItems.ChoiceOf)],
            [.. (await units.GetAllAsync(cancellationToken)).Select(u => new UnitOfMeasureDetail(u.Id, u.Name, u.Abbreviation))],
            [.. (await locations.GetAllAsync(cancellationToken)).Select(LocationDetails.Of)],
            [.. (await suppliers.ListAsync(cancellationToken)).Select(s => new Choice(s.Id, s.Name, s.IsActive))],
            [.. (await departments.GetAllAsync(cancellationToken)).Select(d => new DepartmentDetail(d.Id, d.Name, d.IsActive))],
            ReceivingFields.Of(await settings.GetAsync(cancellationToken)));
    }

    public async Task<IReadOnlyList<ReturnSourceLine>> SourcesAsync(ReturnDirection direction, int partyId, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Returns);
        var sources = await StockReturnEditor.SourcesOfAsync(returns, direction, partyId, cancellationToken);
        var against = await returns.AgainstAsync(direction, [.. sources.Select(s => s.SourceLineId)], cancellationToken);
        return [.. sources.Select(s => new ReturnSourceLine(
            s.SourceLineId, s.FormId, s.FormNumber, s.ItemId, s.LocationId, s.Sublocation, s.BringsStock, s.Quantity,
            against.Where(a => a.SourceLineId == s.SourceLineId).Sum(a => a.Quantity), s.On))];
    }
}

/// <inheritdoc cref="IStockReturnEditor"/>
internal sealed class StockReturnEditor(
    IUnitOfWork unitOfWork, IStockReturnRepository returns, IPurchaseOrderRepository orders, IMaterialTransferRepository transfers,
    ISupplierRepository suppliers, IDepartmentRepository departments, IStockPoster stock, IFormNumberSource numbers, ICurrentUser current,
    IChangeFeed changes, SaveOnce once) : IStockReturnEditor
{
    private const string CorrectedText = "Corrected on its return";

    public async Task<int> SaveAsync(StockReturnSaveRequest request, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.Returns);
        var id = await OnceAsync(ReturnStatus.Draft, request, async () => (await PrepareAsync(request, user.Id, cancellationToken)).Return.Id, cancellationToken);
        changes.Published(ChangeArea.Returns, id);
        return id;
    }

    public async Task<int> ReturnAsync(StockReturnSaveRequest request, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.Returns);
        // Nothing when it was sent before: what it settled was told then.
        Settled? settled = null;
        var id = await OnceAsync(
            ReturnStatus.Returned, request,
            async () =>
            {
                var prepared = await PrepareAsync(request, user.Id, cancellationToken);
                settled = await SettleAsync(prepared, user.Id, cancellationToken);
                return prepared.Return.Id;
            },
            cancellationToken);
        changes.Published(ChangeArea.Returns, id);
        foreach (var orderId in settled?.Orders ?? [])
        {
            changes.Published(ChangeArea.PurchaseOrders, orderId);
        }

        if (settled is { Items.Count: > 0 })
        {
            changes.Published(ChangeArea.Stock, 0);
            foreach (var itemId in settled.Items)
            {
                changes.Published(ChangeArea.Items, itemId);
            }
        }

        return id;
    }

    // A new one is made once, however often its save is sent (docs/adr/0054).
    private Task<int> OnceAsync(ReturnStatus left, StockReturnSaveRequest request, Func<Task<int>> save, CancellationToken cancellationToken) =>
        once.RunAsync(
            request.SaveKey, left, request, TransfersWireJson.Default.StockReturnSaveRequest, async id => (await returns.FindAsync(id, cancellationToken))?.Status,
            save, cancellationToken);

    public async Task ReopenAsync(StockReturnStep step, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(step);
        AccessRules.EnsureCanEdit(current.User, AccessArea.Returns);
        await unitOfWork.RunAsync(
            async () =>
            {
                var found = await LockedAsync(step.Id, step.OpenedSavedAt, cancellationToken);
                if (!StockReturnRules.CanReopen(found.Status))
                {
                    throw new BusinessRuleException($"{found.Number} is a draft, not returned.");
                }

                found.Status = ReturnStatus.Draft;
                await returns.SaveAsync(found, cancellationToken);
                return true;
            },
            cancellationToken);
        changes.Published(ChangeArea.Returns, step.Id);
    }

    public async Task DeleteAsync(StockReturnStep step, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(step);
        AccessRules.EnsureCanEdit(current.User, AccessArea.Returns);
        await unitOfWork.RunAsync(
            async () =>
            {
                var found = await LockedAsync(step.Id, step.OpenedSavedAt, cancellationToken);
                if (found.Lines.Any(SettledLines.WasSettled))
                {
                    throw new BusinessRuleException($"{found.Number} has moved stock, so it is kept. To undo it, reopen it, remove its lines and Return.");
                }

                await returns.DeleteAsync(found.Id, cancellationToken);
                return true;
            },
            cancellationToken);
        changes.Published(ChangeArea.Returns, step.Id);
    }

    /// <summary>What a return to the supplier or from the department can take back, by the line's id.</summary>
    internal static async Task<IReadOnlyList<ReturnSource>> SourcesOfAsync(
        IStockReturnRepository returns, ReturnDirection direction, int partyId, CancellationToken cancellationToken) =>
        direction == ReturnDirection.ToSupplier
            ? await returns.ReceivedFromAsync(partyId, cancellationToken)
            : await returns.IssuedToAsync(partyId, cancellationToken);

    private async Task<StockReturn> LockedAsync(int id, DateTime? openedSavedAt, CancellationToken cancellationToken)
    {
        await returns.LockAsync(id, cancellationToken);
        var found = await returns.FindAsync(id, cancellationToken) ?? throw new BusinessRuleException(StockReturnQueries.GoneText);
        SavedVersionRules.EnsureNotSavedSince(found.Number, found.UpdatedAt, openedSavedAt);
        return found;
    }

    // The return as typed, over the draft saved: a new one numbered; a saved one's lines keep what they last moved, a line
    // taken off that moved stock kept, removed, for Return to reverse; and the lines it can take back.
    private async Task<Prepared> PrepareAsync(StockReturnSaveRequest request, int userId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var typed = StockReturnMapping.Entity(request.Return);
        StockReturn? stored = null;
        Dictionary<int, StockReturnLine> saved = [];
        if (typed.Id == 0)
        {
            (typed.Status, typed.CreatedByUserId) = (ReturnStatus.Draft, userId);
        }
        else
        {
            stored = await LockedAsync(typed.Id, request.OpenedSavedAt, cancellationToken);
            if (!StockReturnRules.CanEdit(stored.Status))
            {
                throw new BusinessRuleException($"{stored.Number} is returned, so it does not change: reopen it first.");
            }

            if ((typed.Direction, typed.SupplierId, typed.DepartmentId) != (stored.Direction, stored.SupplierId, stored.DepartmentId)
                && stored.Lines.Any(SettledLines.WasSettled))
            {
                throw new BusinessRuleException($"{stored.Number} has moved stock, so where it goes, and who to, stay.");
            }

            saved = stored.Lines.ToDictionary(l => l.Id);
            foreach (var line in typed.Lines)
            {
                if (saved.TryGetValue(line.Id, out var was))
                {
                    (line.SettledItemId, line.SettledStandardQuantity, line.SettledLocationId, line.SettledSublocation, line.SettledBringsStock) =
                        (was.SettledItemId, was.SettledStandardQuantity, was.SettledLocationId, was.SettledSublocation, was.SettledBringsStock);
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
        }

        var partyId = await EnsurePartyAsync(typed, stored, cancellationToken);
        var sources = await LockedSourcesAsync(typed, partyId, cancellationToken);
        StockReturnRules.Normalize(typed, sources, saved);
        if (typed.Id == 0)
        {
            typed.Number = await numbers.TakeNumberAsync(FormNumbers.Returns, typed.ReturnedOn.Year, cancellationToken);
        }

        await returns.SaveAsync(typed, cancellationToken);
        return new(typed, sources);
    }

    // What the return can take back, read after holding the orders or transfers its lines name, in id order: a delivery
    // corrected, or a transfer reopened, on another PC at once waits for it, and then sees its lines.
    private async Task<IReadOnlyDictionary<int, ReturnSource>> LockedSourcesAsync(StockReturn typed, int partyId, CancellationToken cancellationToken)
    {
        var before = (await SourcesOfAsync(returns, typed.Direction, partyId, cancellationToken)).ToDictionary(s => s.SourceLineId);
        var named = typed.Lines.Select(StockReturnRules.SourceOf).ToHashSet();
        var forms = before.Values.Where(s => named.Contains(s.SourceLineId)).Select(s => s.FormId).Distinct().Order().ToList();
        if (forms.Count == 0)
        {
            return before;
        }

        foreach (var formId in forms)
        {
            await (typed.Direction == ReturnDirection.ToSupplier ? orders.LockAsync(formId, cancellationToken) : transfers.LockAsync(formId, cancellationToken));
        }

        return (await SourcesOfAsync(returns, typed.Direction, partyId, cancellationToken)).ToDictionary(s => s.SourceLineId);
    }

    // Brings the return's stock up to what its lines say, and locks it. The forms it takes back from are held since
    // PrepareAsync, so what they say can't change under it.
    private async Task<Settled> SettleAsync(Prepared prepared, int userId, CancellationToken cancellationToken)
    {
        var (stockReturn, sources) = prepared;
        if (stockReturn.Lines.Count == 0)
        {
            throw new BusinessRuleException("Enter what is returned first: a line for each item returned.");
        }

        var toSupplier = stockReturn.Direction == ReturnDirection.ToSupplier;
        var sourceIds = stockReturn.Lines.Select(StockReturnRules.SourceOf).Distinct().ToList();
        var forms = sourceIds.Select(id => sources.GetValueOrDefault(id)?.FormId).OfType<int>().Distinct().Order().ToList();
        StockReturnRules.EnsureWithin(stockReturn, sources, await returns.AgainstAsync(stockReturn.Direction, sourceIds, cancellationToken));
        var postings = SettledLines.Plan(stockReturn.Lines).Select(m => Posting(stockReturn, m)).ToList();
        if (postings.Count > 0)
        {
            await stock.PostAsync([.. postings.Where(p => p.To is not null), .. postings.Where(p => p.To is null)], userId, cancellationToken);
        }

        stockReturn.Lines.RemoveAll(l => l.Removed);
        foreach (var line in stockReturn.Lines)
        {
            SettledLines.Settle(line);
        }

        stockReturn.Status = stockReturn.Lines.Count > 0 ? ReturnStatus.Returned : ReturnStatus.Draft;
        await returns.SaveAsync(stockReturn, cancellationToken);
        if (toSupplier)
        {
            await returns.RecountReturnedAsync(forms, cancellationToken);
        }

        return new(toSupplier ? forms : [], [.. postings.Select(p => p.ItemId).Distinct()]);
    }

    // Goods going back to the supplier, out of stock, or materials coming back to storage from the department, into it; or a
    // correction reversing what a line moved.
    private static StockPosting Posting(StockReturn stockReturn, SettleMove move)
    {
        var line = (StockReturnLine)move.Line;
        var outOf = stockReturn.Direction == ReturnDirection.ToSupplier == move.Forward;
        return new StockPosting(
            stockReturn.Direction == ReturnDirection.ToSupplier ? StockMovementType.SupplierReturn : StockMovementType.StoresReturn,
            move.ItemId, move.Quantity, outOf ? move.Place : null, outOf ? null : move.Place,
            FormNumbers.Returns, stockReturn.Id, stockReturn.Number, stockReturn.DepartmentId, move.Forward ? line.Reason : CorrectedText);
    }

    // The supplier or department it's for: one there is, and in use unless the return already names it; its id.
    private async Task<int> EnsurePartyAsync(StockReturn typed, StockReturn? stored, CancellationToken cancellationToken)
    {
        if (typed.Direction == ReturnDirection.ToSupplier)
        {
            var supplier = typed.SupplierId is { } id ? await suppliers.FindAsync(id, cancellationToken) : null;
            if (supplier is null)
            {
                throw new BusinessRuleException("Select the supplier the goods are returned to.");
            }

            if (!supplier.IsActive && supplier.Id != stored?.SupplierId)
            {
                throw new BusinessRuleException($"{supplier.Name} is out of use: select another.");
            }

            return supplier.Id;
        }

        var department = (await departments.GetAllAsync(cancellationToken)).FirstOrDefault(d => d.Id == typed.DepartmentId)
            ?? throw new BusinessRuleException("Select the department the materials are returned from.");
        if (!department.IsActive && department.Id != stored?.DepartmentId)
        {
            throw new BusinessRuleException($"{department.Name} is out of use (Settings → Departments): select another.");
        }

        return department.Id;
    }

    private sealed record Prepared(StockReturn Return, IReadOnlyDictionary<int, ReturnSource> Sources);

    private sealed record Settled(IReadOnlyList<int> Orders, IReadOnlyList<int> Items);
}
