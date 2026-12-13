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

/// <summary>A requisition as the Requisitions screen lists it, with the department asking, by name.</summary>
public sealed record RequisitionSummary(
    int Id, string? Number, RequisitionStatus Status, DateOnly RequestedOn, DateOnly NeededOn, int DepartmentId, string Department, int CreatedByUserId, string? CreatedBy,
    DateTime? UpdatedAt);

/// <summary>A requisition's line: its id (0 for a new one), the item, a unit of its own, what's asked; then approved and released.</summary>
public sealed record RequisitionLineDetail(
    int Id, int ItemId, int UnitId, decimal Quantity, decimal? ApprovedQuantity = null,
    decimal UomFactor = 0m, decimal StandardQuantity = 0m, decimal? ApprovedStandardQuantity = null, decimal ReleasedStandardQuantity = 0m);

/// <summary>A requisition as its form edits it.</summary>
public sealed record RequisitionDetail(
    int Id, string? Number, RequisitionStatus Status, DateOnly RequestedOn, DateOnly NeededOn, int DepartmentId, int IssueFromLocationId, string? Remarks,
    string? Reason, int CreatedByUserId, string? CreatedBy, string? ApprovedBy, DateTime? ApprovedAt, DateTime? UpdatedAt, IReadOnlyList<RequisitionLineDetail> Lines);

/// <summary>A requisition's Save or Submit: a new one has Id 0; <paramref name="OpenedSavedAt"/> is SavedVersionRules'.</summary>
public sealed record RequisitionSaveRequest(RequisitionDetail Requisition, DateTime? OpenedSavedAt);

/// <summary>A step on a saved requisition (Reject, Close Short, Cancel), with why.</summary>
public sealed record RequisitionStep(int Id, DateTime? OpenedSavedAt, string? Reason = null);

/// <summary>A line's approved quantity, in its unit.</summary>
public sealed record ApprovedLine(int LineId, decimal Quantity);

/// <summary>Approve: each line's approved quantity, at most what was asked; a line not named is approved in full.</summary>
public sealed record RequisitionApproval(int Id, DateTime? OpenedSavedAt, IReadOnlyList<ApprovedLine> Lines);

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

/// <summary>A requisition's steps (docs/adr/0024): Edit's to raise, close and cancel; Approve's, not the raiser's, to decide.</summary>
public interface IRequisitionEditor
{
    Task<int> SaveAsync(RequisitionSaveRequest request, CancellationToken cancellationToken);

    /// <summary>Saves it as typed and asks for its approval, numbering it MRS-YYYY-#### the first time; its id.</summary>
    Task<int> SubmitAsync(RequisitionSaveRequest request, CancellationToken cancellationToken);

    Task ApproveAsync(RequisitionApproval approval, CancellationToken cancellationToken);

    Task RejectAsync(RequisitionStep step, CancellationToken cancellationToken);

    /// <summary>Closes an approved requisition whose rest won't be released.</summary>
    Task CloseShortAsync(RequisitionStep step, CancellationToken cancellationToken);

    /// <summary>Cancels one nothing has been released against.</summary>
    Task CancelAsync(RequisitionStep step, CancellationToken cancellationToken);

    /// <summary>Deletes a draft never submitted.</summary>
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
            names.GetValueOrDefault(r.CreatedByUserId), r.UpdatedAt))];
    }

    public async Task<RequisitionDetail> GetAsync(int id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Requisitions);
        var found = await requisitions.FindAsync(id, cancellationToken) ?? throw new BusinessRuleException(GoneText);
        var createdBy = (await users.FindAsync(found.CreatedByUserId, cancellationToken))?.FullName;
        var approvedBy = found.ApprovedByUserId is { } by ? (await users.FindAsync(by, cancellationToken))?.FullName : null;
        return RequisitionMapping.Detail(found, createdBy, approvedBy);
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
    IUnitOfWork unitOfWork, IRequisitionRepository requisitions, IItemRepository items, IDepartmentRepository departments, IFormNumberSource numbers,
    ICurrentUser current, IChangeFeed changes, TimeProvider clock) : IRequisitionEditor
{
    public async Task<int> SaveAsync(RequisitionSaveRequest request, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.Requisitions);
        var id = await unitOfWork.RunAsync(async () => (await PrepareAsync(request, user.Id, null, cancellationToken)).Id, cancellationToken);
        changes.Published(ChangeArea.Requisitions, id);
        return id;
    }

    public Task<int> SubmitAsync(RequisitionSaveRequest request, CancellationToken cancellationToken) => SubmitAsync(request, null, cancellationToken);

    /// <summary>Submit, for one another app sent with an id of its own (docs/adr/0038).</summary>
    internal async Task<int> SubmitAsync(RequisitionSaveRequest request, Guid? sourceId, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.Requisitions);
        var id = await unitOfWork.RunAsync(
            async () =>
            {
                var found = await PrepareAsync(request, user.Id, sourceId, cancellationToken);
                found.Number ??= await numbers.TakeNumberAsync(FormNumbers.Requisitions, found.RequestedOn.Year, cancellationToken);
                found.Status = RequisitionStatus.Submitted;
                found.Reason = null;
                return await requisitions.SaveAsync(found, cancellationToken);
            },
            cancellationToken);
        changes.Published(ChangeArea.Requisitions, id);
        return id;
    }

    public async Task ApproveAsync(RequisitionApproval approval, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanApprove(user, AccessArea.Requisitions);
        await StepAsync(approval.Id, approval.OpenedSavedAt, [RequisitionStatus.Submitted], "submitted", async found =>
        {
            ApprovalRules.EnsureNotRaiser(user.Id, found.CreatedByUserId, found.Number ?? "this requisition");
            var names = (await items.ListAsync(cancellationToken)).ToDictionary(i => i.Id, i => i.Name);
            foreach (var line in found.Lines)
            {
                RequisitionRules.Approve(line, approval.Lines.FirstOrDefault(a => a.LineId == line.Id)?.Quantity, names.GetValueOrDefault(line.ItemId, "An item"));
            }

            if (found.Lines.All(l => l.ApprovedQuantity == 0m))
            {
                throw new BusinessRuleException("Nothing is approved on any line: reject it instead, saying why.");
            }

            found.Status = RequisitionStatus.Approved;
            found.ApprovedByUserId = user.Id;
            found.ApprovedAt = clock.GetLocalNow().DateTime;
            found.Reason = null;
        }, checkEdit: false, cancellationToken);
    }

    public Task RejectAsync(RequisitionStep step, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanApprove(user, AccessArea.Requisitions);
        return StepAsync(step.Id, step.OpenedSavedAt, [RequisitionStatus.Submitted], "submitted", found =>
        {
            ApprovalRules.EnsureNotRaiser(user.Id, found.CreatedByUserId, found.Number ?? "this requisition");
            found.Reason = TextRules.Required(step.Reason, Requisition.ReasonMaxLength, "why it's rejected");
            found.Status = RequisitionStatus.Rejected;
            return Task.CompletedTask;
        }, checkEdit: false, cancellationToken);
    }

    public Task CloseShortAsync(RequisitionStep step, CancellationToken cancellationToken) =>
        StepAsync(step.Id, step.OpenedSavedAt, [RequisitionStatus.Approved, RequisitionStatus.PartlyReleased], "approved", found =>
        {
            found.Reason = TextRules.Required(step.Reason, Requisition.ReasonMaxLength, "why the rest won't be released");
            found.Status = RequisitionStatus.ClosedShort;
            return Task.CompletedTask;
        }, checkEdit: true, cancellationToken);

    public Task CancelAsync(RequisitionStep step, CancellationToken cancellationToken) =>
        StepAsync(step.Id, step.OpenedSavedAt, [RequisitionStatus.Submitted, RequisitionStatus.Approved, RequisitionStatus.Rejected], "raised and nothing released against it", found =>
        {
            if (found.Lines.Any(l => l.ReleasedStandardQuantity > 0m))
            {
                throw new BusinessRuleException($"Materials have been released against {found.Number}: close it short instead.");
            }

            found.Reason = TextRules.Required(step.Reason, Requisition.ReasonMaxLength, "why it's cancelled");
            found.Status = RequisitionStatus.Cancelled;
            return Task.CompletedTask;
        }, checkEdit: true, cancellationToken);

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Requisitions);
        await unitOfWork.RunAsync(
            async () =>
            {
                var stored = await requisitions.FindAsync(id, cancellationToken) ?? throw new BusinessRuleException(RequisitionQueries.GoneText);
                if (stored.Number is not null)
                {
                    throw new BusinessRuleException($"{stored.Number} has been submitted, so it's kept: cancel it instead.");
                }

                await requisitions.DeleteAsync(id, cancellationToken);
                return true;
            },
            cancellationToken);
        changes.Published(ChangeArea.Requisitions, id);
    }

    // A step on a saved requisition in one of the steps it can be taken from, over the requisition as the form opened it.
    private async Task StepAsync(
        int id, DateTime? openedSavedAt, RequisitionStatus[] from, string fromWords, Func<Requisition, Task> take, bool checkEdit, CancellationToken cancellationToken)
    {
        if (checkEdit)
        {
            AccessRules.EnsureCanEdit(current.User, AccessArea.Requisitions);
        }

        await unitOfWork.RunAsync(
            async () =>
            {
                var found = await requisitions.FindAsync(id, cancellationToken) ?? throw new BusinessRuleException(RequisitionQueries.GoneText);
                SavedVersionRules.EnsureNotSavedSince(found.Number ?? "the draft requisition", found.UpdatedAt, openedSavedAt);
                if (!from.Contains(found.Status))
                {
                    throw new BusinessRuleException($"{found.Number ?? "The draft"} is {Words(found.Status)}, not {fromWords}.");
                }

                await take(found);
                await requisitions.SaveAsync(found, cancellationToken);
                return true;
            },
            cancellationToken);
        changes.Published(ChangeArea.Requisitions, id);
    }

    // The requisition as typed, over a draft or rejected one saved: its lines as typed, a line naming one not its own a new one.
    private async Task<Requisition> PrepareAsync(RequisitionSaveRequest request, int userId, Guid? sourceId, CancellationToken cancellationToken)
    {
        var typed = RequisitionMapping.Entity(request.Requisition);
        typed.CreatedByUserId = userId;
        typed.SourceId = sourceId;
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
    public static RequisitionDetail Detail(Requisition r, string? createdBy, string? approvedBy) => new(
        r.Id, r.Number, r.Status, r.RequestedOn, r.NeededOn, r.DepartmentId, r.IssueFromLocationId, r.Remarks, r.Reason, r.CreatedByUserId, createdBy, approvedBy, r.ApprovedAt,
        r.UpdatedAt,
        [.. r.Lines.Select(l => new RequisitionLineDetail(
            l.Id, l.ItemId, l.UnitId, l.Quantity, l.ApprovedQuantity, l.UomFactor, l.StandardQuantity, l.ApprovedStandardQuantity, l.ReleasedStandardQuantity))]);

    public static Requisition Entity(RequisitionDetail d) => new()
    {
        Id = d.Id,
        RequestedOn = d.RequestedOn,
        NeededOn = d.NeededOn,
        DepartmentId = d.DepartmentId,
        IssueFromLocationId = d.IssueFromLocationId,
        Remarks = d.Remarks,
        Lines = [.. d.Lines.Select(l => new RequisitionLine { Id = l.Id, ItemId = l.ItemId, UnitId = l.UnitId, Quantity = l.Quantity })],
    };
}
