using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.UseCases.Changes;

namespace TinapayanMMS.UseCases.Accounts;

/// <summary>What a master reset is asked with: the word typed to say it's meant, and the administrator's own password.</summary>
public sealed record MasterResetRequest(string Password, string Confirmation);

/// <summary>
/// Settings → Master Reset, an administrator's alone (docs/adr/0028): MMS as on the day it was installed, every
/// record, form, stock level and setting gone but the account of the administrator who asks, who stays signed in. MMS
/// Server backs the database up first, and nothing is emptied if it can't.
/// </summary>
public interface IMasterReset
{
    /// <summary>Resets everything; the name of the backup taken just before.</summary>
    Task<string> ResetAsync(MasterResetRequest request, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IMasterReset"/>
internal sealed class MasterReset(IUnitOfWork unitOfWork, IServerBackups backups, IDatabaseReset reset, ICurrentUser current, IChangeFeed changes) : IMasterReset
{
    /// <summary>The word typed, in capitals, to say a master reset is meant.</summary>
    public const string ConfirmationWord = "RESET";

    public async Task<string> ResetAsync(MasterResetRequest request, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureAdministrator(user);
        if (!string.Equals(request.Confirmation?.Trim(), ConfirmationWord, StringComparison.Ordinal))
        {
            throw new BusinessRuleException($"Type {ConfirmationWord}, in capitals, to confirm that you want to reset everything.");
        }

        if (!PasswordRules.Verify(request.Password, user.PasswordHash, user.PasswordSalt, user.PasswordIterations))
        {
            throw new BusinessRuleException("Your password is incorrect.");
        }

        // One unit of work holds the writes' lock from before the backup to the reset's commit: a save another PC makes
        // meanwhile waits, so it's in the backup or comes after the reset, never lost between them.
        var file = await unitOfWork.RunAsync(
            async () =>
            {
                var taken = Path.GetFileName(await backups.BackUpAsync(BackupKind.BeforeStartOver, cancellationToken));
                await reset.ResetAsync(user.Id, current.SessionId, cancellationToken);
                return taken;
            },
            cancellationToken);
        foreach (var area in Enum.GetValues<ChangeArea>())
        {
            changes.Published(area, 0);
        }

        return file;
    }
}
