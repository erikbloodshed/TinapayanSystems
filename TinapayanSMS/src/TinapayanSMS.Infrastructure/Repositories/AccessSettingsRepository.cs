using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Rules;
using TinapayanSMS.ApplicationCore.Interfaces;
using TinapayanSMS.Domain.Entities;

namespace TinapayanSMS.Infrastructure.Repositories;

/// <summary>
/// The app's password and auto-lock, in their one row. TinapayanRMS's, reading through EF Core where RMS reads through
/// Dapper, and stamping a password's change from the clock it's given, as PackRepository stamps a pack's.
/// </summary>
public sealed class AccessSettingsRepository(IDbContextFactory<TinapayanSMSDbContext> dbContextFactory, TimeProvider? clock = null)
    : IAccessSettingsRepository
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public async Task<AccessSettings> GetAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.AccessSettings.AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == AccessSettings.SingletonId, cancellationToken)
            ?? new AccessSettings();
    }

    public async Task CreatePasswordAsync(string password, CancellationToken cancellationToken)
    {
        PasswordRules.EnsureValid(password, PasswordRules.MinLength);
        var hashed = await Task.Run(() => PasswordRules.Hash(password, PasswordRules.MinLength), cancellationToken);

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var settings = await FindAsync(dbContext, cancellationToken);
        if (settings.HasPassword)
        {
            throw new BusinessRuleException("A password has been set already: sign in with it.");
        }

        SetPassword(settings, hashed);
        // Two first saves at once can't both land: the second's insert of row 1 is refused by its key.
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> VerifyAsync(string password, CancellationToken cancellationToken)
    {
        var settings = await GetAsync(cancellationToken);
        return settings.HasPassword && await Task.Run(
            () => PasswordRules.Verify(password, settings.PasswordHash!, settings.PasswordSalt!, settings.PasswordIterations),
            cancellationToken);
    }

    public async Task ChangePasswordAsync(string currentPassword, string newPassword, CancellationToken cancellationToken)
    {
        PasswordRules.EnsureValid(newPassword, PasswordRules.MinLength);
        if (!await VerifyAsync(currentPassword, cancellationToken))
        {
            throw new BusinessRuleException("That isn't the current password.");
        }

        var hashed = await Task.Run(() => PasswordRules.Hash(newPassword, PasswordRules.MinLength), cancellationToken);

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var settings = await FindAsync(dbContext, cancellationToken);
        SetPassword(settings, hashed);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task SetAutoLockMinutesAsync(int minutes, CancellationToken cancellationToken)
    {
        PasswordRules.EnsureValidAutoLock(minutes);

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var settings = await FindAsync(dbContext, cancellationToken);
        settings.AutoLockMinutes = minutes;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>The tracked row, or a new one added to the context to be saved.</summary>
    private static async Task<AccessSettings> FindAsync(TinapayanSMSDbContext dbContext, CancellationToken cancellationToken)
    {
        var settings = await dbContext.AccessSettings.FirstOrDefaultAsync(s => s.Id == AccessSettings.SingletonId, cancellationToken);
        if (settings is null)
        {
            settings = new AccessSettings();
            dbContext.AccessSettings.Add(settings);
        }

        return settings;
    }

    private void SetPassword(AccessSettings settings, (byte[] Hash, byte[] Salt, int Iterations) hashed)
    {
        settings.PasswordHash = hashed.Hash;
        settings.PasswordSalt = hashed.Salt;
        settings.PasswordIterations = hashed.Iterations;
        settings.PasswordChangedAt = _clock.GetLocalNow().DateTime;
    }
}
