using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.ApplicationCore.Interfaces;

/// <summary>The keys the business's other apps connect with (docs/adr/0038).</summary>
public interface IAppKeyRepository
{
    /// <summary>The key with that hash, with its user and their rights; null when there's none, or its user is no longer active.</summary>
    Task<AppKey?> FindAsync(byte[] keyHash, CancellationToken cancellationToken);

    /// <summary>Every key, by name.</summary>
    Task<IReadOnlyList<AppKey>> ListAsync(CancellationToken cancellationToken);

    Task<int> AddAsync(AppKey key, CancellationToken cancellationToken);

    Task DeleteAsync(int id, CancellationToken cancellationToken);

    /// <summary>Moves a key's last-used time on.</summary>
    Task TouchAsync(int id, DateTime now, CancellationToken cancellationToken);
}
