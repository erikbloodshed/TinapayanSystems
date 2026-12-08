using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;

namespace TinapayanMMS.UseCases.Accounts;

/// <summary>The signed-in user's own account (Settings → My Account): who they are, their password, signing out.</summary>
public interface IMyAccount
{
    Task<SignedInUser> GetAsync(CancellationToken cancellationToken);

    Task ChangePasswordAsync(PasswordChange change, CancellationToken cancellationToken);

    /// <summary>Ends the session the request came with.</summary>
    Task SignOutAsync(CancellationToken cancellationToken);
}

/// <inheritdoc cref="IMyAccount"/>
internal sealed class MyAccount(
    IUnitOfWork unitOfWork, IUserRepository users, ISessionRepository sessions, ICurrentUser current, TimeProvider clock) : IMyAccount
{
    public Task<SignedInUser> GetAsync(CancellationToken cancellationToken) => Task.FromResult(SignIn.Describe(current.User));

    public Task ChangePasswordAsync(PasswordChange change, CancellationToken cancellationToken) =>
        unitOfWork.RunAsync(
            async () =>
            {
                var user = await users.FindAsync(current.User.Id, cancellationToken)
                    ?? throw new NotSignedInException();
                if (!PasswordRules.Verify(change.CurrentPassword, user.PasswordHash, user.PasswordSalt, user.PasswordIterations))
                {
                    throw new BusinessRuleException("The current password isn't right.");
                }

                (user.PasswordHash, user.PasswordSalt, user.PasswordIterations) = PasswordRules.Hash(change.NewPassword);
                user.PasswordChangedAt = clock.GetLocalNow().DateTime;
                await users.SaveAsync(user, cancellationToken);
                return true;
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
