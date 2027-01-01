using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Mms;

/// <summary>
/// Production's requisitions between here and the warehouse (TinapayanMMS): issued here and sent, asked after until they're
/// finished with, and what a count-in found short told. A slip is kept here before it's sent, so a lost answer or a server
/// that's off loses nothing: it stays as not sent yet, and goes again under the same id.
/// </summary>
public sealed class WarehouseRequisitions(IRequisitionRepository requisitions, IMmsWarehouse warehouse, TimeProvider clock)
{
    private DateTime Now => clock.GetLocalNow().DateTime;

    /// <summary>Every slip with its lines and releases, newest first, as it was last kept here.</summary>
    public Task<IReadOnlyList<MaterialRequisition>> GetAllAsync(CancellationToken cancellationToken) => requisitions.GetAllAsync(cancellationToken);

    /// <summary>A Storekeeper counts in the lots released (IRequisitionRepository.CountInAsync): what's short is told on the next <see cref="RefreshAsync"/>.</summary>
    public Task CountInAsync(MaterialRequisition slip, IReadOnlyDictionary<int, decimal?> counts, string countedBy, CancellationToken cancellationToken) =>
        requisitions.CountInAsync(slip.Id, counts, countedBy, Now, cancellationToken);

    /// <summary>
    /// Issues the schedule's slip and sends it (<see cref="SendAsync"/>), after asking how its last one stands, so lots released
    /// against that meanwhile aren't asked for again.
    /// </summary>
    /// <returns>The slip as it was issued, and why it isn't sent yet; null when it is, or there's nothing to ask for.</returns>
    public async Task<(MaterialRequisition Slip, string? NotSent)> IssueAsync(int savedPlanId, string? shift, string requestedBy, CancellationToken cancellationToken)
    {
        foreach (var last in (await requisitions.GetAllAsync(cancellationToken)).Where(r => r.SavedPlanId == savedPlanId && RequisitionRules.IsOpen(r)))
        {
            await AskIfReachedAsync(last, cancellationToken);
        }

        var slip = await requisitions.IssueAsync(savedPlanId, shift, requestedBy, Now, cancellationToken);
        return (slip, await SendAsync(slip, cancellationToken));
    }

    /// <summary>
    /// Sends a slip the warehouse hasn't said it has, then calls off there what it took the place of. One the warehouse refuses is
    /// deleted here and its reason thrown, as nothing was asked for; its schedule's last one stands again.
    /// </summary>
    /// <returns>Why it isn't sent yet, when MMS Server can't be reached; null once it is.</returns>
    public async Task<string?> SendAsync(MaterialRequisition slip, CancellationToken cancellationToken)
    {
        var all = await requisitions.GetAllAsync(cancellationToken);
        var kept = all.FirstOrDefault(r => r.Id == slip.Id) ?? throw new BusinessRuleException($"{RequisitionRules.NameOf(slip)} no longer exists: it was taken back on another computer.");
        if (kept.ReplacedBy is not null)
        {
            throw new BusinessRuleException($"Another requisition took the place of {RequisitionRules.NameOf(slip)}, so it is not sent.");
        }

        try
        {
            if (RequisitionRules.AsksTheWarehouse(kept) && RequisitionRules.StatusOf(kept) is null)
            {
                await FileAsync(kept, cancellationToken);
            }
        }
        catch (MmsUnavailableException ex)
        {
            return ex.Message;
        }

        try
        {
            foreach (var replaced in all.Where(r => r.SavedPlanId == kept.SavedPlanId && RequisitionRules.IsReplaced(r)))
            {
                await CallOffAsync(replaced, $"Another took its place for {replaced.ScheduleNumber}.", cancellationToken);
            }
        }
        catch (MmsUnavailableException)
        {
            // This one is sent; the last is called off when MMS Server next answers (RefreshAsync).
        }

        return null;
    }

    /// <summary>
    /// Brings every slip up to date with MMS, newest first: sends what isn't sent yet, calls off what another took the place of,
    /// tells it what count-ins found short, and asks after those it may still have something to say of. A slip it refuses doesn't
    /// stop the others; a server that can't be reached does, as it wouldn't answer for the next either.
    /// </summary>
    /// <returns>Why it couldn't, for one or for all; null when it could, or there was nothing to ask.</returns>
    public async Task<string?> RefreshAsync(CancellationToken cancellationToken)
    {
        string? trouble = null;
        var refused = new HashSet<Guid>();
        foreach (var slip in await requisitions.GetAllAsync(cancellationToken))
        {
            try
            {
                trouble = await TellShortAsync(slip, cancellationToken) ?? trouble;
                if (RequisitionRules.IsReplaced(slip) && !refused.Contains(slip.ReplacedBy!.Value))
                {
                    await CallOffAsync(slip, $"Another took its place for {slip.ScheduleNumber}.", cancellationToken);
                }
                else if (RequisitionRules.StepOf(slip) == RequisitionStep.ToSend)
                {
                    await FileAsync(slip, cancellationToken);
                }
                else if (RequisitionRules.IsOpen(slip))
                {
                    await AskAsync(slip, cancellationToken);
                }
            }
            catch (MmsUnavailableException ex)
            {
                return ex.Message;
            }
            catch (BusinessRuleException ex)
            {
                trouble = $"{RequisitionRules.NameOf(slip)}: {ex.Message}";
                if (RequisitionRules.StepOf(slip) == RequisitionStep.ToSend)
                {
                    refused.Add(slip.SourceId);
                    trouble += " It was taken back: issue it again once that is corrected.";
                }
            }
        }

        return trouble;
    }

    /// <summary>Cancels a slip nothing has been released against, in MMS. One MMS no longer has is cancelled here.</summary>
    public Task CancelAsync(MaterialRequisition slip, string reason, CancellationToken cancellationToken) => CallOffAsync(slip, reason, cancellationToken);

    private async Task AskAsync(MaterialRequisition slip, CancellationToken cancellationToken) =>
        await requisitions.TakeAsync(slip.Id, await warehouse.GetAsync(slip.SourceId, cancellationToken), Now, cancellationToken);

    private async Task AskIfReachedAsync(MaterialRequisition slip, CancellationToken cancellationToken)
    {
        try
        {
            await AskAsync(slip, cancellationToken);
        }
        catch (Exception ex) when (ex is MmsUnavailableException or BusinessRuleException)
        {
            // It's issued on what's known here.
        }
    }

    private async Task FileAsync(MaterialRequisition slip, CancellationToken cancellationToken)
    {
        MmsRequisition filed;
        try
        {
            filed = await warehouse.FileAsync(slip.SourceId, RequisitionRules.RequestFor(slip), cancellationToken);
        }
        catch (BusinessRuleException)
        {
            await requisitions.DeleteUnsentAsync(slip.Id, cancellationToken);
            throw;
        }

        await requisitions.TakeAsync(slip.Id, filed, Now, cancellationToken);
    }

    /// <summary>Cancels it in MMS, or closes it short when something was released against it. When MMS won't, it's as MMS says it stands.</summary>
    private async Task CallOffAsync(MaterialRequisition slip, string reason, CancellationToken cancellationToken)
    {
        MmsRequisition said;
        try
        {
            said = await warehouse.CancelAsync(slip.SourceId, reason, cancellationToken);
        }
        catch (BusinessRuleException)
        {
            try
            {
                said = await warehouse.GetAsync(slip.SourceId, cancellationToken);
            }
            catch (BusinessRuleException)
            {
                // It never got there, or MMS was put back to a time before it did.
                await requisitions.MarkGoneAsync(slip.Id, Now, cancellationToken);
                return;
            }
        }

        await requisitions.TakeAsync(slip.Id, said, Now, cancellationToken);
    }

    /// <summary>Tells MMS once. A return it refuses isn't told again: the warehouse has put that lot right its own way.</summary>
    private async Task<string?> TellShortAsync(MaterialRequisition slip, CancellationToken cancellationToken)
    {
        string? refusal = null;
        foreach (var (id, missing) in RequisitionRules.ReturnsToSend(slip))
        {
            try
            {
                await warehouse.ReturnAsync(id, missing, cancellationToken);
            }
            catch (BusinessRuleException ex)
            {
                refusal = $"{RequisitionRules.NameOf(slip)}: MMS did not accept the shortage. {ex.Message} Settle it with the warehouse.";
            }

            await requisitions.MarkReturnSentAsync(id, Now, cancellationToken);
        }

        return refusal;
    }
}
