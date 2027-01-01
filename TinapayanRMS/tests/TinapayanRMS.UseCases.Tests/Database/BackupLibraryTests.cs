using AwesomeAssertions;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.UseCases.Database;

namespace TinapayanRMS.UseCases.Tests.Database;

/// <summary>
/// The backups folder as the screens see it: Back Up Now takes a manual backup, which the Backups page shows as Manual, and
/// Reset Database empties the database only with its name and the app's password typed.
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
    [Arguments("tinapayan", "open sesame", "That is not tinapayanrms, so nothing was changed.")]
    [Arguments("TinapayanRMS", "open sesame", "That is not tinapayanrms, so nothing was changed.")]
    [Arguments("tinapayanrms", "open says me", "That is not the application's password, so nothing was changed.")]
    [Arguments("tinapayanrms", null, "That is not the application's password, so nothing was changed.")]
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
}
