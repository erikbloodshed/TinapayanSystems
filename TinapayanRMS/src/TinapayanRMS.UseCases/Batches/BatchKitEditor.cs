using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;

namespace TinapayanRMS.UseCases.Batches;

/// <summary>
/// What the Batches screen writes: a batch's lines put in another kit, through to the stored lines each stands for
/// (<see cref="BatchLine.Targets"/>), every use's for an extra. A kit only lays a batch out, so nothing is priced. A
/// refusal is a <see cref="BusinessRuleException"/>, in words for the shop's staff; lines saved since are a
/// <see cref="SavedSinceException"/>, after which the screen reads again.
/// </summary>
public interface IBatchKitEditor
{
    /// <summary>
    /// Puts <paramref name="lines"/> in the kit <paramref name="kitId"/> (null for the batch's own), all or none, stamping
    /// each record they're part of as saved now (IKitRepository.PutInKitAsync).
    /// </summary>
    Task PutInKitAsync(IReadOnlyCollection<BatchLine> lines, int? kitId, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IBatchKitEditor"/>
public sealed class BatchKitEditor(IKitRepository kitRepository) : IBatchKitEditor
{
    public Task PutInKitAsync(IReadOnlyCollection<BatchLine> lines, int? kitId, CancellationToken cancellationToken) =>
        kitRepository.PutInKitAsync([.. lines.SelectMany(l => l.Targets)], kitId, cancellationToken);
}
