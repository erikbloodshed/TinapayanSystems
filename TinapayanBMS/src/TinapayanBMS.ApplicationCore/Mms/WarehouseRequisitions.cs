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
        requisitions.CountInAsync(slip.Id, slip.Version, counts, countedBy, Now, cancellationToken);

    /// <summary>Issues the schedule's slip and sends it, once those it takes the place of are cancelled (<see cref="SendAsync"/>).</summary>
    /// <returns>The slip as it was issued, and why it isn't sent yet; null when it is, or there's nothing to ask for.</returns>
    public async Task<(MaterialRequisition Slip, string? NotSent)> IssueAsync(int savedPlanId, string? shift, string requestedBy, CancellationToken cancellationToken)
    {
        var slip = await requisitions.IssueAsync(savedPlanId, shift, requestedBy, Now, cancellationToken);
        return (slip, await SendAsync(slip, cancellationToken));
    }

    /// <summary>
    /// Sends a slip the warehouse hasn't said it has, first cancelling there what it takes the place of: an earlier revision's,
    /// or one that was rejected, unless something was released against it. One the warehouse refuses is deleted here and its
    /// reason thrown, as nothing was asked for.
    /// </summary>
    /// <returns>Why it isn't sent yet, when MMS Server can't be reached; null once it is.</returns>
    public async Task<string?> SendAsync(MaterialRequisition slip, CancellationToken cancellationToken)
    {
        try
        {
            var all = await requisitions.GetAllAsync(cancellationToken);
            foreach (var replaced in all.Where(r => r.SavedPlanId == slip.SavedPlanId && r.Id < slip.Id && RequisitionRules.IsReplaced(r, all)))
            {
                await CancelReplacedAsync(replaced, cancellationToken);
            }

            if (RequisitionRules.AsksTheWarehouse(slip))
            {
                await FileAsync(slip, cancellationToken);
            }

            return null;
        }
        catch (MmsUnavailableException ex)
        {
            return ex.Message;
        }
    }

    /// <summary>
    /// Asks after every slip MMS may still have something to say of, cancels those another took the place of while it couldn't be
    /// reached, and tells it what count-ins found short and it hasn't heard yet. A slip it refuses to answer for doesn't stop the
    /// others; a server that can't be reached does, as it wouldn't answer for the next either.
    /// </summary>
    /// <returns>Why it couldn't, for one or for all; null when it could, or there was nothing to ask.</returns>
    public async Task<string?> RefreshAsync(CancellationToken cancellationToken)
    {
        string? trouble = null;
        var all = await requisitions.GetAllAsync(cancellationToken);
        foreach (var slip in all)
        {
            try
            {
                await TellShortAsync(slip, cancellationToken);
                if (RequisitionRules.IsReplaced(slip, all))
                {
                    await CancelReplacedAsync(slip, cancellationToken);
                }
                else if (RequisitionRules.IsOpen(slip))
                {
                    await requisitions.TakeAsync(slip.Id, await warehouse.GetAsync(slip.SourceId, cancellationToken), Now, cancellationToken);
                }
            }
            catch (MmsUnavailableException ex)
            {
                return ex.Message;
            }
            catch (BusinessRuleException ex)
            {
                trouble ??= $"{RequisitionRules.NameOf(slip)}: {ex.Message}";
            }
        }

        return trouble;
    }

    /// <summary>Cancels a slip nothing has been released against, in MMS; its own words when it won't.</summary>
    public async Task CancelAsync(MaterialRequisition slip, string reason, CancellationToken cancellationToken) =>
        await requisitions.TakeAsync(slip.Id, await warehouse.CancelAsync(slip.SourceId, reason, cancellationToken), Now, cancellationToken);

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

    private async Task CancelReplacedAsync(MaterialRequisition replaced, CancellationToken cancellationToken)
    {
        if (RequisitionRules.StatusOf(replaced) is null && !await ReachedItAsync(replaced, cancellationToken))
        {
            await requisitions.DeleteUnsentAsync(replaced.Id, cancellationToken);
            return;
        }

        try
        {
            await CancelAsync(replaced, $"Another took its place for {replaced.ScheduleNumber}.", cancellationToken);
        }
        catch (BusinessRuleException)
        {
            // Released against since it was last asked after: it stands, and its lots are counted in.
            await requisitions.TakeAsync(replaced.Id, await warehouse.GetAsync(replaced.SourceId, cancellationToken), Now, cancellationToken);
        }
    }

    /// <summary>Whether MMS has a slip it never answered for: only its answer was lost.</summary>
    private async Task<bool> ReachedItAsync(MaterialRequisition slip, CancellationToken cancellationToken)
    {
        try
        {
            await warehouse.GetAsync(slip.SourceId, cancellationToken);
            return true;
        }
        catch (BusinessRuleException)
        {
            return false;
        }
    }

    private async Task TellShortAsync(MaterialRequisition slip, CancellationToken cancellationToken)
    {
        foreach (var (id, missing) in RequisitionRules.ReturnsToSend(slip))
        {
            await warehouse.ReturnAsync(id, missing, cancellationToken);
            await requisitions.MarkReturnSentAsync(id, Now, cancellationToken);
        }
    }
}
