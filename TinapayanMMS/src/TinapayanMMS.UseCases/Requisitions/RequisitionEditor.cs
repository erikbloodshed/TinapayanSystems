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

namespace TinapayanMMS.UseCases.Requisitions;

/// <summary>A requisition as the Requisitions screen lists it, with the department asking, by name, and its slip's number.</summary>
public sealed record RequisitionSummary(
    int Id, string? Number, RequisitionStatus Status, DateOnly RequestedOn, DateOnly NeededOn, int DepartmentId, string Department, int CreatedByUserId, string? CreatedBy,
    DateTime? UpdatedAt, string? SlipNumber = null);

/// <summary>A requisition's line: its id (0 for a new one), the item, a unit of its own, what's asked; then what's released.</summary>
public sealed record RequisitionLineDetail(
    int Id, int ItemId, int UnitId, decimal Quantity, decimal UomFactor = 0m, decimal StandardQuantity = 0m, decimal ReleasedStandardQuantity = 0m);

/// <summary>A requisition as its form edits it: the department's slip and its number, typed in as it's released.</summary>
public sealed record RequisitionDetail(
    int Id, string? Number, RequisitionStatus Status, DateOnly RequestedOn, DateOnly NeededOn, int DepartmentId, int IssueFromLocationId, string? Remarks,
    string? Reason, int CreatedByUserId, string? CreatedBy, DateTime? UpdatedAt, IReadOnlyList<RequisitionLineDetail> Lines, string? SlipNumber = null);

/// <summary>A requisition's Save: a new one has Id 0; <paramref name="OpenedSavedAt"/> is SavedVersionRules'.</summary>
public sealed record RequisitionSaveRequest(RequisitionDetail Requisition, DateTime? OpenedSavedAt);

/// <summary>A step on a saved requisition (Close Short, Cancel), with why.</summary>
public sealed record RequisitionStep(int Id, DateTime? OpenedSavedAt, string? Reason = null);

/// <summary>What a requisition's form picks from.</summary>
public sealed record RequisitionChoices(
    IReadOnlyList<ReceivingItemChoice> Items, IReadOnlyList<UnitOfMeasureDetail> Units, IReadOnlyList<LocationDetail> Locations, IReadOnlyList<DepartmentDetail> Departments);

/// <summary>The Requisitions screen's reads, with Requisitions' View right.</summary>
public interface IRequisitionQueries
{
    Task<IReadOnlyList<RequisitionSummary>> ListAsync(CancellationToken cancellationToken);

    Task<RequisitionDetail> GetAsync(int id, CancellationToken cancellationToken);

    Task<RequisitionChoices> GetChoicesAsync(CancellationToken cancellationToken);
}

/// <summary>
/// A requisition's steps, with Requisitions' Edit right (docs/adr/0024, 0041): saved as a draft until it's released
/// (IReleaseEditor), which numbers it. Nothing waits for an approval.
/// </summary>
public interface IRequisitionEditor
{
    /// <summary>Saves it as typed, a draft; its id.</summary>
    Task<int> SaveAsync(RequisitionSaveRequest request, CancellationToken cancellationToken);

    /// <summary>Closes one partly released before releases went in one go, whose rest won't be released.</summary>
    Task CloseShortAsync(RequisitionStep step, CancellationToken cancellationToken);

    /// <summary>Cancels one numbered before releases went in one go that nothing has been released against.</summary>
    Task CancelAsync(RequisitionStep step, CancellationToken cancellationToken);

    /// <summary>Deletes a draft never numbered.</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IRequisitionQueries"/>
internal sealed class RequisitionQueries(
    IRequisitionRepository requisitions, IItemRepository items, IUnitOfMeasureRepository units, ILocationRepository locations,
    IDepartmentRepository departments, IUserRepository users, ICurrentUser current) : IRequisitionQueries
{
    public const string GoneText = "That requisition isn't there any more. It may have been deleted on another PC.";

    public async Task<IReadOnlyList<RequisitionSummary>> ListAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Requisitions);
        var names = (await users.ListAsync(cancellationToken)).ToDictionary(u => u.Id, u => u.FullName);
        var asking = (await departments.GetAllAsync(cancellationToken)).ToDictionary(d => d.Id, d => d.Name);
        return [.. (await requisitions.ListAsync(cancellationToken)).Select(r => new RequisitionSummary(
            r.Id, r.Number, r.Status, r.RequestedOn, r.NeededOn, r.DepartmentId, asking.GetValueOrDefault(r.DepartmentId, "?"), r.CreatedByUserId,
            names.GetValueOrDefault(r.CreatedByUserId), r.UpdatedAt, r.SlipNumber))];
    }

    public async Task<RequisitionDetail> GetAsync(int id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Requisitions);
        var found = await requisitions.FindAsync(id, cancellationToken) ?? throw new BusinessRuleException(GoneText);
        var createdBy = (await users.FindAsync(found.CreatedByUserId, cancellationToken))?.FullName;
        return RequisitionMapping.Detail(found, createdBy);
    }

    public async Task<RequisitionChoices> GetChoicesAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Requisitions);
        return new(
            [.. (await items.ListAsync(cancellationToken)).Select(i => new ReceivingItemChoice(
                i.Id, i.Code, i.Name, i.IsActive, i.TracksExpiry, i.ShelfLifeDays, i.DefaultLocationId, i.DefaultSublocation,
                i.StandardUnitId, i.PurchasingUnitId, i.PurchasingFactor, i.IssuingUnitId, i.IssuingFactor))],
            [.. (await units.GetAllAsync(cancellationToken)).Select(u => new UnitOfMeasureDetail(u.Id, u.Name, u.Abbreviation))],
            [.. (await locations.GetAllAsync(cancellationToken)).Select(LocationDetails.Of)],
            [.. (await departments.GetAllAsync(cancellationToken)).Select(d => new DepartmentDetail(d.Id, d.Name, d.IsActive))]);
    }
}

/// <inheritdoc cref="IRequisitionEditor"/>
internal sealed class RequisitionEditor(
    IUnitOfWork unitOfWork, IRequisitionRepository requisitions, IItemRepository items, IDepartmentRepository departments, ICurrentUser current, IChangeFeed changes)
    : IRequisitionEditor
{
    public async Task<int> SaveAsync(RequisitionSaveRequest request, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.Requisitions);
        var id = await unitOfWork.RunAsync(async () => (await PrepareAsync(request, user.Id, cancellationToken)).Id, cancellationToken);
        changes.Published(ChangeArea.Requisitions, id);
        return id;
    }

    public Task CloseShortAsync(RequisitionStep step, CancellationToken cancellationToken) =>
        StepAsync(step.Id, step.OpenedSavedAt, [RequisitionStatus.PartlyReleased], "partly released", found =>
        {
            found.Reason = TextRules.Required(step.Reason, Requisition.ReasonMaxLength, "why the rest won't be released");
            found.Status = RequisitionStatus.ClosedShort;
        }, cancellationToken);

    public Task CancelAsync(RequisitionStep step, CancellationToken cancellationToken) =>
        StepAsync(step.Id, step.OpenedSavedAt, [RequisitionStatus.Draft], "a draft", found =>
        {
            if (found.Number is null)
            {
                throw new BusinessRuleException("A draft never released is deleted, not cancelled.");
            }

            found.Reason = TextRules.Required(step.Reason, Requisition.ReasonMaxLength, "why it's cancelled");
            found.Status = RequisitionStatus.Cancelled;
        }, cancellationToken);

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Requisitions);
        await unitOfWork.RunAsync(
            async () =>
            {
                var stored = await requisitions.FindAsync(id, cancellationToken) ?? throw new BusinessRuleException(RequisitionQueries.GoneText);
                if (stored.Number is not null)
                {
                    throw new BusinessRuleException($"{stored.Number} is numbered, so it's kept: cancel it instead.");
                }

                await requisitions.DeleteAsync(id, cancellationToken);
                return true;
            },
            cancellationToken);
        changes.Published(ChangeArea.Requisitions, id);
    }

    // A step on a saved requisition in one of the steps it can be taken from, over the requisition as the form opened it.
    private async Task StepAsync(
        int id, DateTime? openedSavedAt, RequisitionStatus[] from, string fromWords, Action<Requisition> take, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Requisitions);

        await unitOfWork.RunAsync(
            async () =>
            {
                var found = await requisitions.FindAsync(id, cancellationToken) ?? throw new BusinessRuleException(RequisitionQueries.GoneText);
                SavedVersionRules.EnsureNotSavedSince(found.Number ?? "the draft requisition", found.UpdatedAt, openedSavedAt);
                if (!from.Contains(found.Status))
                {
                    throw new BusinessRuleException($"{found.Number ?? "The draft"} is {Words(found.Status)}, not {fromWords}.");
                }

                take(found);
                await requisitions.SaveAsync(found, cancellationToken);
                return true;
            },
            cancellationToken);
        changes.Published(ChangeArea.Requisitions, id);
    }

    // The requisition as typed, over a draft saved: its lines as typed, a line naming one not its own a new one.
    private async Task<Requisition> PrepareAsync(RequisitionSaveRequest request, int userId, CancellationToken cancellationToken)
    {
        var typed = RequisitionMapping.Entity(request.Requisition);
        typed.CreatedByUserId = userId;
        typed.Status = RequisitionStatus.Draft;
        Requisition? stored = null;
        if (typed.Id != 0)
        {
            stored = await requisitions.FindAsync(typed.Id, cancellationToken) ?? throw new BusinessRuleException(RequisitionQueries.GoneText);
            SavedVersionRules.EnsureNotSavedSince(stored.Number ?? "the draft requisition", stored.UpdatedAt, request.OpenedSavedAt);
            if (!RequisitionRules.CanEditLines(stored.Status))
            {
                throw new BusinessRuleException($"{stored.Number} is {Words(stored.Status)}, so it doesn't change.");
            }

            foreach (var line in typed.Lines.Where(l => stored.Lines.All(s => s.Id != l.Id)))
            {
                line.Id = 0;
            }

            (typed.Status, typed.Number, typed.CreatedByUserId, typed.Reason, typed.SourceId) = (stored.Status, stored.Number, stored.CreatedByUserId, stored.Reason, stored.SourceId);
        }

        RequisitionRules.Normalize(typed, await ReceivingItems.OfAsync(items, typed.Lines.Select(l => l.ItemId), cancellationToken));
        await EnsureDepartmentAsync(typed.DepartmentId, stored?.DepartmentId, cancellationToken);
        await requisitions.SaveAsync(typed, cancellationToken);
        return typed;
    }

    // The department asking: one of the list, and in use, unless it's the one the requisition already names.
    private async Task EnsureDepartmentAsync(int departmentId, int? storedId, CancellationToken cancellationToken)
    {
        var department = (await departments.GetAllAsync(cancellationToken)).FirstOrDefault(d => d.Id == departmentId)
            ?? throw new BusinessRuleException("That department isn't there any more. It may have been deleted on another PC: pick another.");
        if (!department.IsActive && departmentId != storedId)
        {
            throw new BusinessRuleException($"{department.Name} is out of use (Settings → Departments): pick another.");
        }
    }

    internal static string Words(RequisitionStatus status) => status switch
    {
        RequisitionStatus.PartlyReleased => "partly released",
        RequisitionStatus.ClosedShort => "closed short",
        _ => status.ToString().ToLowerInvariant(),
    };
}

/// <summary>A requisition to and from what crosses the wire.</summary>
internal static class RequisitionMapping
{
    public static RequisitionDetail Detail(Requisition r, string? createdBy) => new(
        r.Id, r.Number, r.Status, r.RequestedOn, r.NeededOn, r.DepartmentId, r.IssueFromLocationId, r.Remarks, r.Reason, r.CreatedByUserId, createdBy, r.UpdatedAt,
        [.. r.Lines.Select(l => new RequisitionLineDetail(l.Id, l.ItemId, l.UnitId, l.Quantity, l.UomFactor, l.StandardQuantity, l.ReleasedStandardQuantity))],
        r.SlipNumber);

    public static Requisition Entity(RequisitionDetail d) => new()
    {
        Id = d.Id,
        RequestedOn = d.RequestedOn,
        NeededOn = d.NeededOn,
        DepartmentId = d.DepartmentId,
        IssueFromLocationId = d.IssueFromLocationId,
        Remarks = d.Remarks,
        SlipNumber = d.SlipNumber,
        Lines = [.. d.Lines.Select(l => new RequisitionLine { Id = l.Id, ItemId = l.ItemId, UnitId = l.UnitId, Quantity = l.Quantity })],
    };
}
