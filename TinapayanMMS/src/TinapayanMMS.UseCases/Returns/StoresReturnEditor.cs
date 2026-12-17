using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Changes;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.UseCases.Returns;

/// <summary>A return to stores as the Returns screen lists it, with the department it comes back from, by name.</summary>
public sealed record StoresReturnSummary(int Id, string? Number, ReceiptStatus Status, DateOnly ReturnedOn, int DepartmentId, string Department, DateTime? UpdatedAt);

/// <summary>A return's line: how much of a release's line comes back, in standard units, to the lot and place it left.</summary>
public sealed record StoresReturnLineDetail(int ReleaseLineId, decimal Quantity, int? TypedInUnitId = null);

/// <summary>A return to stores as its form edits it.</summary>
public sealed record StoresReturnDetail(
    int Id, string? Number, ReceiptStatus Status, DateOnly ReturnedOn, int DepartmentId, string? Remarks, string? PostedBy, DateTime? PostedAt, DateTime? UpdatedAt,
    IReadOnlyList<StoresReturnLineDetail> Lines);

public sealed record StoresReturnSaveRequest(StoresReturnDetail Return, DateTime? OpenedSavedAt);

/// <summary>
/// A release's line that can come back: the release, its department, the item, lot and place, what was released and what
/// posted returns have brought back, in standard units.
/// </summary>
public sealed record ReturnableLine(
    int ReleaseLineId, string ReleaseNumber, DateOnly ReleasedOn, int DepartmentId, string Department, int ItemId, int LotId, string LotNumber, DateOnly? ExpiryDate,
    int LocationId, string Location, string Sublocation, decimal Released, decimal Returned)
{
    public decimal StillOut => Released - Returned;
}

/// <summary>What a return's form picks from: the items, their units, and every release line, by department.</summary>
public sealed record StoresReturnChoices(IReadOnlyList<ReceivingItemChoice> Items, IReadOnlyList<UnitOfMeasureDetail> Units, IReadOnlyList<ReturnableLine> Lines);

/// <summary>The Returns screen's reads, with Returns' View right.</summary>
public interface IStoresReturnQueries
{
    Task<IReadOnlyList<StoresReturnSummary>> ListAsync(CancellationToken cancellationToken);

    Task<StoresReturnDetail> GetAsync(int id, CancellationToken cancellationToken);

    Task<StoresReturnChoices> GetChoicesAsync(CancellationToken cancellationToken);
}

/// <summary>A return to stores' Save, Post and Delete, with Returns' Edit right.</summary>
public interface IStoresReturnEditor
{
    Task<int> SaveAsync(StoresReturnSaveRequest request, CancellationToken cancellationToken);

    /// <summary>Saves and posts it: numbered RTS-YYYY-####, its lines back into stock where they left. It never changes after.</summary>
    Task<int> PostAsync(StoresReturnSaveRequest request, CancellationToken cancellationToken);

    Task DeleteAsync(int id, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IStoresReturnQueries"/>
internal sealed class StoresReturnQueries(
    IStoresReturnRepository returns, IReleaseRepository releases, IItemRepository items, IUnitOfMeasureRepository units, ILocationRepository locations,
    IDepartmentRepository departments, IStockReads stock, IUserRepository users, ICurrentUser current) : IStoresReturnQueries
{
    public const string GoneText = "That return isn't there any more. It may have been deleted on another PC.";

    public async Task<IReadOnlyList<StoresReturnSummary>> ListAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Returns);
        var from = (await departments.GetAllAsync(cancellationToken)).ToDictionary(d => d.Id, d => d.Name);
        return [.. (await returns.ListAsync(cancellationToken)).Select(r => new StoresReturnSummary(
            r.Id, r.Number, r.Status, r.ReturnedOn, r.DepartmentId, from.GetValueOrDefault(r.DepartmentId, "?"), r.UpdatedAt))];
    }

    public async Task<StoresReturnDetail> GetAsync(int id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Returns);
        var found = await returns.FindAsync(id, cancellationToken) ?? throw new BusinessRuleException(GoneText);
        var postedBy = found.PostedByUserId is { } by ? (await users.FindAsync(by, cancellationToken))?.FullName : null;
        return new(
            found.Id, found.Number, found.Status, found.ReturnedOn, found.DepartmentId, found.Remarks, postedBy, found.PostedAt, found.UpdatedAt,
            [.. found.Lines.Select(l => new StoresReturnLineDetail(l.ReleaseLineId, l.Quantity))]);
    }

    public async Task<StoresReturnChoices> GetChoicesAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Returns);
        return new(
            [.. (await items.ListAsync(cancellationToken)).Select(i => new ReceivingItemChoice(
                i.Id, i.Code, i.Name, i.IsActive, i.TracksExpiry, i.ShelfLifeDays, i.DefaultLocationId, i.DefaultSublocation,
                i.StandardUnitId, i.PurchasingUnitId, i.PurchasingFactor, i.IssuingUnitId, i.IssuingFactor))],
            [.. (await units.GetAllAsync(cancellationToken)).Select(u => new UnitOfMeasureDetail(u.Id, u.Name, u.Abbreviation))],
            await ReturnableAsync(returns, releases, locations, departments, stock, cancellationToken));
    }

    /// <summary>Every release's lines, with what posted returns have brought back of each.</summary>
    internal static async Task<IReadOnlyList<ReturnableLine>> ReturnableAsync(
        IStoresReturnRepository returns, IReleaseRepository releases, ILocationRepository locations, IDepartmentRepository departments, IStockReads stock,
        CancellationToken cancellationToken)
    {
        var all = await releases.ListAsync(cancellationToken);
        var returned = await returns.ReturnedAsync(cancellationToken);
        var places = (await locations.GetAllAsync(cancellationToken)).ToDictionary(l => l.Id, l => l.Name);
        var asking = (await departments.GetAllAsync(cancellationToken)).ToDictionary(d => d.Id, d => d.Name);
        var lots = await stock.LotsByIdAsync([.. all.SelectMany(r => r.Lines).Select(l => l.LotId).Distinct()], cancellationToken);
        return [.. all.SelectMany(r => r.Lines.OrderBy(l => l.SortOrder).Select(l => new ReturnableLine(
            l.Id, r.Number, r.ReleasedOn, r.DepartmentId, asking.GetValueOrDefault(r.DepartmentId, "?"), l.ItemId, l.LotId, lots.TryGetValue(l.LotId, out var lot) ? lot.LotNumber : "?", lot?.ExpiryDate,
            l.LocationId, places.GetValueOrDefault(l.LocationId, "?"), l.Sublocation, l.Quantity, returned.GetValueOrDefault(l.Id))))];
    }
}

/// <inheritdoc cref="IStoresReturnEditor"/>
internal sealed class StoresReturnEditor(
    IUnitOfWork unitOfWork, IStoresReturnRepository returns, IReleaseRepository releases, ILocationRepository locations, IDepartmentRepository departments,
    IStockReads lots, IItemRepository items, IFormNumberSource numbers, IStockPoster stock, ICurrentUser current, IChangeFeed changes, TimeProvider clock) : IStoresReturnEditor
{
    public const string PostedText = "A posted return never changes. Put a mistake right with a release or an adjustment.";

    public Task<int> SaveAsync(StoresReturnSaveRequest request, CancellationToken cancellationToken) => SaveAsync(request, null, cancellationToken);

    /// <summary>Save, for a draft another app sent with an id of its own (docs/adr/0038).</summary>
    internal async Task<int> SaveAsync(StoresReturnSaveRequest request, Guid? sourceId, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.Returns);
        var id = await unitOfWork.RunAsync(async () => (await PrepareAsync(request, user.Id, sourceId, cancellationToken)).Id, cancellationToken);
        changes.Published(ChangeArea.Returns, id);
        return id;
    }

    public async Task<int> PostAsync(StoresReturnSaveRequest request, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.Returns);
        var (id, itemIds) = await unitOfWork.RunAsync(
            async () =>
            {
                await releases.LockLinesAsync([.. request.Return.Lines.Select(l => l.ReleaseLineId)], cancellationToken);
                var found = await PrepareAsync(request, user.Id, null, cancellationToken);
                found.Number = await numbers.TakeNumberAsync(FormNumbers.StoresReturns, found.ReturnedOn.Year, cancellationToken);
                found.Status = ReceiptStatus.Posted;
                found.PostedByUserId = user.Id;
                found.PostedAt = clock.GetLocalNow().DateTime;
                await returns.SaveAsync(found, cancellationToken);
                await stock.PostAsync(
                    [.. found.Lines.Select(l => new StockPosting(
                        StockMovementType.StoresReturn, l.ItemId, l.LotId, l.Quantity, null, new StockPlace(l.LocationId, l.Sublocation),
                        FormNumbers.StoresReturns, found.Id, found.Number, found.DepartmentId, found.Remarks))],
                    user.Id,
                    cancellationToken);
                return (found.Id, found.Lines.Select(l => l.ItemId).Distinct().ToList());
            },
            cancellationToken);
        changes.Published(ChangeArea.Returns, id);
        changes.Published(ChangeArea.Stock, 0);
        foreach (var itemId in itemIds)
        {
            changes.Published(ChangeArea.Items, itemId);
        }

        return id;
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Returns);
        await unitOfWork.RunAsync(
            async () =>
            {
                var stored = await returns.FindAsync(id, cancellationToken) ?? throw new BusinessRuleException(StoresReturnQueries.GoneText);
                if (stored.Status != ReceiptStatus.Draft)
                {
                    throw new BusinessRuleException(PostedText);
                }

                await returns.DeleteAsync(id, cancellationToken);
                return true;
            },
            cancellationToken);
        changes.Published(ChangeArea.Returns, id);
    }

    // The return as typed: a department, then lines of that department's releases, none bringing back more than is still out.
    private async Task<StoresReturn> PrepareAsync(StoresReturnSaveRequest request, int userId, Guid? sourceId, CancellationToken cancellationToken)
    {
        var d = request.Return;
        var found = new StoresReturn
        {
            Id = d.Id,
            ReturnedOn = d.ReturnedOn,
            DepartmentId = d.DepartmentId,
            Remarks = TextRules.Optional(d.Remarks, StoresReturn.RemarksMaxLength, "the remarks"),
            CreatedByUserId = userId,
            SourceId = sourceId,
        };
        if (found.DepartmentId <= 0)
        {
            throw new BusinessRuleException("Pick the department it comes back from.");
        }

        if (d.Lines.Count == 0)
        {
            throw new BusinessRuleException("A return needs a line: what comes back.");
        }

        found.Lines = await LinesAsync(d, found.DepartmentId, cancellationToken);

        if (found.Id != 0)
        {
            var stored = await returns.FindAsync(found.Id, cancellationToken) ?? throw new BusinessRuleException(StoresReturnQueries.GoneText);
            if (stored.Status != ReceiptStatus.Draft)
            {
                throw new BusinessRuleException(PostedText);
            }

            SavedVersionRules.EnsureNotSavedSince("the draft return", stored.UpdatedAt, request.OpenedSavedAt);
            (found.CreatedByUserId, found.SourceId) = (stored.CreatedByUserId, stored.SourceId);
        }

        await returns.SaveAsync(found, cancellationToken);
        return found;
    }

    // The lines as typed, each from one of the department's releases, none bringing back more of a release's line than is still out.
    private async Task<List<StoresReturnLine>> LinesAsync(StoresReturnDetail d, int departmentId, CancellationToken cancellationToken)
    {
        var lines = new List<StoresReturnLine>();
        var returnable = (await StoresReturnQueries.ReturnableAsync(returns, releases, locations, departments, lots, cancellationToken)).ToDictionary(l => l.ReleaseLineId);
        var known = (await items.ListAsync(cancellationToken)).ToDictionary(i => i.Id);
        var names = known.ToDictionary(i => i.Key, i => i.Value.Name);
        foreach (var (line, i) in d.Lines.Select((l, i) => (l, i + 1)))
        {
            if (!returnable.TryGetValue(line.ReleaseLineId, out var released))
            {
                throw new BusinessRuleException($"Line {i}: pick what comes back, from one of the department's releases.");
            }

            if (known.TryGetValue(released.ItemId, out var item))
            {
                UnitConversionRules.EnsureTypedIn(i, item, line.TypedInUnitId);
            }

            if (released.DepartmentId != departmentId)
            {
                throw new BusinessRuleException($"Line {i}: {released.ReleaseNumber} went to {released.Department}, not the department this return comes back from.");
            }

            var quantity = Math.Round(line.Quantity, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero);
            if (quantity <= 0m || quantity > ItemRules.MaxQuantity)
            {
                throw new BusinessRuleException($"Line {i}: type how much comes back, above 0.");
            }

            lines.Add(new StoresReturnLine
            {
                SortOrder = i, ReleaseLineId = released.ReleaseLineId, ItemId = released.ItemId, LotId = released.LotId, LocationId = released.LocationId,
                Sublocation = released.Sublocation, Quantity = quantity,
            });
        }

        foreach (var group in lines.GroupBy(l => l.ReleaseLineId))
        {
            var released = returnable[group.Key];
            if (group.Sum(l => l.Quantity) > released.StillOut)
            {
                throw new BusinessRuleException(
                    $"Only {released.StillOut:#,0.####} of {names.GetValueOrDefault(released.ItemId, "the item")}, lot {released.LotNumber}, from {released.ReleaseNumber} is still out.");
            }
        }

        return lines;
    }
}
