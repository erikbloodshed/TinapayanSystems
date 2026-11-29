using AwesomeAssertions;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.UseCases.Database;

namespace TinapayanRMS.UseCases.Tests.Database;

/// <summary>
/// The backups folder as the screens see it: Back Up Now takes a manual backup, which the Database tab shows as Manual, and
/// Start Over empties the database only with its name and the app's password typed.
/// </summary>
public class BackupLibraryTests
{
    [Test]
    public async Task Back_Up_Now_takes_a_manual_backup()
    {
        var backups = new RecordingBackups();

        var taken = await new BackupLibrary(backups, new Access(password: null)).BackUpNowAsync(CancellationToken.None);

        backups.Kinds.Should().Equal(BackupKind.Manual);
        taken.Kind.Should().Be(BackupKind.Manual);
    }

    [Test]
    public async Task Start_Over_goes_ahead_with_the_database_name_and_the_password()
    {
        var backups = new RecordingBackups();

        var safety = await new BackupLibrary(backups, new Access("open sesame")).StartOverAsync(" tinapayanrms ", "open sesame", CancellationToken.None);

        backups.StartedOver.Should().Be(1);
        safety.Kind.Should().Be(BackupKind.BeforeStartOver);
    }

    [Test]
    [Arguments("tinapayan", "open sesame", "That isn't tinapayanrms, so nothing was changed.")]
    [Arguments("TinapayanRMS", "open sesame", "That isn't tinapayanrms, so nothing was changed.")]
    [Arguments("tinapayanrms", "open says me", "That isn't the app's password, so nothing was changed.")]
    [Arguments("tinapayanrms", null, "That isn't the app's password, so nothing was changed.")]
    public async Task Start_Over_is_refused_with_anything_else_typed_and_nothing_is_emptied(string typedName, string? password, string refusal)
    {
        var backups = new RecordingBackups();

        var startOver = () => new BackupLibrary(backups, new Access("open sesame")).StartOverAsync(typedName, password, CancellationToken.None);

        (await startOver.Should().ThrowAsync<BusinessRuleException>()).WithMessage(refusal);
        backups.StartedOver.Should().Be(0);
    }

    [Test]
    public async Task With_no_password_set_the_name_is_enough()
    {
        var backups = new RecordingBackups();
        var library = new BackupLibrary(backups, new Access(password: null));

        (await library.HasPasswordAsync(CancellationToken.None)).Should().BeFalse();
        await library.StartOverAsync("tinapayanrms", null, CancellationToken.None);

        backups.StartedOver.Should().Be(1);
    }

    /// <summary>The app's password, <paramref name="password"/>, or none when it's null.</summary>
    private sealed class Access(string? password) : IAccessSettingsRepository
    {
        public Task<AccessSettings> GetAsync(CancellationToken cancellationToken) => Task.FromResult(new AccessSettings
        {
            PasswordHash = password is null ? null : [1],
            PasswordSalt = password is null ? null : [2],
        });

        public Task<bool> VerifyAsync(string attempt, CancellationToken cancellationToken) => Task.FromResult(password is not null && attempt == password);

        public Task CreatePasswordAsync(string newPassword, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task ChangePasswordAsync(string currentPassword, string newPassword, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task SetAutoLockMinutesAsync(int minutes, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    /// <summary>Takes nothing, but says what it was asked to take.</summary>
    private sealed class RecordingBackups : IDatabaseBackups
    {
        public List<BackupKind> Kinds { get; } = [];

        public int StartedOver { get; private set; }

        public string Folder => @"C:\Backups";

        public Task<string> DatabaseNameAsync(CancellationToken cancellationToken) => Task.FromResult("tinapayanrms");

        public Task<DatabaseBackup> StartOverAsync(CancellationToken cancellationToken)
        {
            StartedOver++;
            return Task.FromResult(new DatabaseBackup(@"C:\Backups\before.backup", "tinapayanrms", BackupKind.BeforeStartOver, new DateTime(2026, 11, 29, 9, 0, 0), 1));
        }

        public Task<DatabaseBackup> BackUpAsync(BackupKind kind, CancellationToken cancellationToken)
        {
            Kinds.Add(kind);
            return Task.FromResult(new DatabaseBackup(@"C:\Backups\taken.backup", "tinapayanrms", kind, new DateTime(2026, 11, 21, 9, 0, 0), 1));
        }

        public void EnsureFolder() => throw new NotSupportedException();

        public IReadOnlyList<DatabaseBackup> List() => throw new NotSupportedException();

        public Task<DatabaseBackup?> NewestAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<DatabaseBackup?> BackUpDailyIfDueAsync(DateTime now, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<DatabaseBackup> CopyInAsync(string sourcePath, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task CopyToAsync(DatabaseBackup backup, string destinationPath, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<BackupHeader> InspectAsync(DatabaseBackup backup, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RestoredBackup> RestoreAsync(DatabaseBackup backup, CancellationToken cancellationToken) => throw new NotSupportedException();

        public void Delete(DatabaseBackup backup) => throw new NotSupportedException();

        public Task<bool> RecoverInterruptedRestoreAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<BackupProof> ProveAsync(DatabaseBackup backup, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
