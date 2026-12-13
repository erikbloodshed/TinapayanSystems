using System.Security.Cryptography;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Changes;

namespace TinapayanMMS.UseCases.Accounts;

/// <summary>A connected app as Settings → Server lists it; with no user or department for a key that only reads.</summary>
public sealed record AppKeyDetail(int Id, string Name, AppKeyUse Opens, string? User, string? Department, DateTime CreatedAt, DateTime? LastUsedAt);

/// <summary>A key to make: which app it's for and what it opens; for production's, the user what it files is raised by, and the department it asks for.</summary>
public sealed record AppKeyRequest(string Name, int? UserId, int? DepartmentId, AppKeyUse Opens = AppKeyUse.Production);

/// <summary>Settings → Server's Connected Apps (docs/adr/0038), an administrator's alone.</summary>
public interface IAppKeys
{
    Task<IReadOnlyList<AppKeyDetail>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Makes a key, and gives it: the only time it's ever told.</summary>
    Task<string> CreateAsync(AppKeyRequest request, CancellationToken cancellationToken);

    /// <summary>Removes a key: the app holding it is refused from its next request.</summary>
    Task RemoveAsync(int id, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IAppKeys"/>
internal sealed class AppKeys(
    IAppKeyRepository keys, IUserRepository users, IDepartmentRepository departments, ICurrentUser current, TimeProvider clock, IChangeFeed changes) : IAppKeys
{
    public async Task<IReadOnlyList<AppKeyDetail>> ListAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureAdministrator(current.User);
        var names = (await departments.GetAllAsync(cancellationToken)).ToDictionary(d => d.Id, d => d.Name);
        return [.. (await keys.ListAsync(cancellationToken))
            .Select(k => new AppKeyDetail(
                k.Id, k.Name, k.Opens, k.User?.FullName, k.DepartmentId is { } department ? names.GetValueOrDefault(department, "?") : null, k.CreatedAt, k.LastUsedAt))];
    }

    public async Task<string> CreateAsync(AppKeyRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureAdministrator(current.User);
        var name = TextRules.Required(request.Name, AppKey.NameMaxLength, "which app the key is for");
        if ((await keys.ListAsync(cancellationToken)).Any(k => k.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new BusinessRuleException($"{name} has a key already. Remove it first, then make another: the old one stops working then.");
        }

        // A key that only reads files nothing, so it needs nobody to raise it nor a department to ask for.
        if (request.Opens == AppKeyUse.Production)
        {
            await EnsureCanAskForProductionAsync(request, cancellationToken);
        }

        // Letters and digits alone, so a double click picks all of it.
        var key = "mms" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        var forProduction = request.Opens == AppKeyUse.Production;
        await keys.AddAsync(
            new AppKey
            {
                Name = name, KeyHash = SessionTokens.HashOf(key), Opens = request.Opens, UserId = forProduction ? request.UserId : null,
                DepartmentId = forProduction ? request.DepartmentId : null, CreatedAt = clock.GetLocalNow().DateTime,
            },
            cancellationToken);
        changes.Published(ChangeArea.ServerSettings, 0);
        return key;
    }

    private async Task EnsureCanAskForProductionAsync(AppKeyRequest request, CancellationToken cancellationToken)
    {
        var user = request.UserId is { } id ? await users.FindAsync(id, cancellationToken) : null;
        if (user is not { IsActive: true })
        {
            throw new BusinessRuleException("Pick the user its requisitions are raised by.");
        }

        // A user of the app's own: nobody approves what they raised (docs/adr/0024), so a person's would be kept from approving them.
        if (user.IsAdministrator || !AccessRules.CanEdit(user, AccessArea.Requisitions) || !AccessRules.CanEdit(user, AccessArea.Returns))
        {
            throw new BusinessRuleException(
                $"{user.FullName} won't do. Add a user for the app alone in Settings → Users: not an administrator, with the Edit right in Requisitions and Returns and no other.");
        }

        if ((await departments.GetAllAsync(cancellationToken)).All(d => d.Id != request.DepartmentId || !d.IsActive))
        {
            throw new BusinessRuleException("Pick the department it asks for, one in use in Settings → Departments.");
        }
    }

    public async Task RemoveAsync(int id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureAdministrator(current.User);
        await keys.DeleteAsync(id, cancellationToken);
        changes.Published(ChangeArea.ServerSettings, 0);
    }
}
