using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Presentation.Tests.Plan;

/// <summary>
/// The saved plans, whose reads of a schedule's Batch Sheets can be held back once they've been answered
/// (<see cref="HoldAnswers"/>), as a busy PC's can be: what the screen gets then is what was true when it asked.
/// </summary>
internal sealed class HeldSheets(ISavedPlanRepository plans) : ISavedPlanRepository
{
    private TaskCompletionSource? _held;

    /// <summary>Holds back every read of the sheets from now on, until the returned one is completed; later reads only until <see cref="AnswerAtOnce"/>.</summary>
    public TaskCompletionSource HoldAnswers() => _held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The reads from now on are answered at once; those held stay held.</summary>
    public void AnswerAtOnce() => _held = null;

    public async Task<IReadOnlyList<BatchSheet>> GetSheetsAsync(int planId, CancellationToken cancellationToken)
    {
        var held = _held;
        var sheets = await plans.GetSheetsAsync(planId, CancellationToken.None);
        if (held is not null)
        {
            await held.Task;
        }

        return sheets;
    }

    public Task<IReadOnlyList<SavedPlan>> GetAllAsync(CancellationToken cancellationToken) => plans.GetAllAsync(cancellationToken);

    public Task<SavedPlan> SaveAsync(SavedPlan plan, CancellationToken cancellationToken) => plans.SaveAsync(plan, cancellationToken);

    public Task DeleteAsync(int id, uint version, CancellationToken cancellationToken) => plans.DeleteAsync(id, version, cancellationToken);

    public Task<SavedPlan> ApproveAsync(int id, uint version, string approvedBy, DateTime approvedAt, CancellationToken cancellationToken) =>
        plans.ApproveAsync(id, version, approvedBy, approvedAt, cancellationToken);

    public Task<SavedPlan> ReviseAsync(int id, uint version, DateTime revisedAt, CancellationToken cancellationToken) =>
        plans.ReviseAsync(id, version, revisedAt, cancellationToken);

    public Task<IReadOnlyList<ProductionOrder>> GetOrdersToScheduleAsync(DateOnly day, int planId, CancellationToken cancellationToken) =>
        plans.GetOrdersToScheduleAsync(day, planId, cancellationToken);

    public Task<IReadOnlyList<OrderSummary>> GetScheduledOrdersAsync(CancellationToken cancellationToken) => plans.GetScheduledOrdersAsync(cancellationToken);

    public Task<IReadOnlyList<SheetToWeigh>> GetSheetsToWeighAsync(CancellationToken cancellationToken) => plans.GetSheetsToWeighAsync(cancellationToken);

    public Task<IReadOnlyList<BatchSheet>> IssueSheetsAsync(
        int planId, uint planVersion, IReadOnlyList<BatchSheet> drafts, DateTime issuedAt, CancellationToken cancellationToken) =>
        plans.IssueSheetsAsync(planId, planVersion, drafts, issuedAt, cancellationToken);
}
