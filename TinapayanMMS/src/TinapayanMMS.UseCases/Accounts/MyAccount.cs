using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.UseCases.Changes;

namespace TinapayanMMS.UseCases.Accounts;

/// <summary>
/// The signed-in user's own account (Settings → My Account): who they are, their password, where their new forms start,
/// signing out.
/// </summary>
public interface IMyAccount
{
    Task<SignedInUser> GetAsync(CancellationToken cancellationToken);

    Task ChangePasswordAsync(PasswordChange change, CancellationToken cancellationToken);

    /// <summary>Sets the user's own default location, an active one, or null for the business's default; gives them back as changed.</summary>
    Task<SignedInUser> SetDefaultLocationAsync(DefaultLocationChange change, CancellationToken cancellationToken);

    /// <summary>Ends the session the request came with.</summary>
    Task SignOutAsync(CancellationToken cancellationToken);
}

/// <inheritdoc cref="IMyAccount"/>
internal sealed class MyAccount(
    IUnitOfWork unitOfWork, IUserRepository users, ILocationRepository locations, ISessionRepository sessions, ICurrentUser current,
    IChangeFeed changes, TimeProvider clock) : IMyAccount
{
    public Task<SignedInUser> GetAsync(CancellationToken cancellationToken) => Task.FromResult(SignIn.Describe(current.User));

    public async Task ChangePasswordAsync(PasswordChange change, CancellationToken cancellationToken)
    {
        await unitOfWork.RunAsync(
            async () =>
            {
                var user = await users.FindAsync(current.User.Id, cancellationToken)
                    ?? throw new NotSignedInException();
                if (!PasswordRules.Verify(change.CurrentPassword, user.PasswordHash, user.PasswordSalt, user.PasswordIterations))
                {
                    throw new BusinessRuleException("The current password is incorrect.");
                }

                (user.PasswordHash, user.PasswordSalt, user.PasswordIterations) = AccountPasswordRules.Hash(change.NewPassword);
                user.PasswordChangedAt = clock.GetLocalNow().DateTime;
                await users.SaveAsync(user, cancellationToken);
                return true;
            },
            cancellationToken);

        // The user counts as saved since: Settings → Users would have its Save refused.
        changes.Published(ChangeArea.Users, current.User.Id);
    }

    public Task<SignedInUser> SetDefaultLocationAsync(DefaultLocationChange change, CancellationToken cancellationToken) =>
        unitOfWork.RunAsync(
            async () =>
            {
                if (change.LocationId is { } id && !(await locations.GetAllAsync(cancellationToken)).Any(l => l.Id == id && l.IsActive))
                {
                    throw new BusinessRuleException("That location is no longer in use. Select another.");
                }

                await users.SetDefaultLocationAsync(current.User.Id, change.LocationId, cancellationToken);
                var user = await users.FindAsync(current.User.Id, cancellationToken) ?? throw new NotSignedInException();
                return SignIn.Describe(user);
            },
            cancellationToken);

    public async Task SignOutAsync(CancellationToken cancellationToken)
    {
        if (current.SessionId != 0)
        {
            await sessions.EndAsync(current.SessionId, clock.GetLocalNow().DateTime, cancellationToken);
        }
    }
}
