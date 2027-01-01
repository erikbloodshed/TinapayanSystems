using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.Infrastructure.Configurations;

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.Property(u => u.UserName).HasMaxLength(User.UserNameMaxLength);
        builder.HasIndex(u => u.UserName).IsUnique();
        builder.Property(u => u.FullName).HasMaxLength(User.FullNameMaxLength);
        builder.Property(u => u.PasswordHash).HasMaxLength(64);
        builder.Property(u => u.PasswordSalt).HasMaxLength(64);
        builder.HasMany(u => u.Rights).WithOne().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);

        // A personal default goes with its location: the user's forms start at the business's default again.
        builder.HasOne<Location>().WithMany().HasForeignKey(u => u.DefaultLocationId).OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class UserAccessRightConfiguration : IEntityTypeConfiguration<UserAccessRight>
{
    public void Configure(EntityTypeBuilder<UserAccessRight> builder)
    {
        builder.Property(r => r.Area).HasConversion<AccessAreaConverter>().HasMaxLength(20);
        builder.HasIndex(r => new { r.UserId, r.Area }).IsUnique();
    }
}

public sealed class UserSessionConfiguration : IEntityTypeConfiguration<UserSession>
{
    public void Configure(EntityTypeBuilder<UserSession> builder)
    {
        builder.Property(s => s.TokenHash).HasMaxLength(UserSession.TokenHashLength);
        builder.HasIndex(s => s.TokenHash).IsUnique();
        builder.Property(s => s.PcName).HasMaxLength(UserSession.PcNameMaxLength);
        builder.HasOne(s => s.User).WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class SecuritySettingsConfiguration : IEntityTypeConfiguration<SecuritySettings>
{
    public void Configure(EntityTypeBuilder<SecuritySettings> builder)
    {
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_SecuritySettings_SessionHours", "session_hours BETWEEN 1 AND 168");
            table.HasCheckConstraint("CK_SecuritySettings_AutoLockMinutes", "auto_lock_minutes BETWEEN 0 AND 240");
        });
    }
}

public sealed class FormSeriesConfiguration : IEntityTypeConfiguration<FormSeries>
{
    public void Configure(EntityTypeBuilder<FormSeries> builder)
    {
        builder.HasKey(f => new { f.Series, f.Year });
        builder.Property(f => f.Series).HasMaxLength(FormSeries.SeriesMaxLength);
        builder.ToTable(table => table.HasCheckConstraint("CK_FormSeries_Next", "next >= 1"));
    }
}

/// <summary>
/// A right's area as it's kept, its name. The names of the areas Material Transfers took the place of, Requisitions and
/// Releases (docs/adr/0050), read as Material Transfers, so a user's rights for them carry over without a migration
/// touching them; the user's next save keeps them as one Material Transfers row (AccessRules.Normalize).
/// </summary>
public sealed class AccessAreaConverter : ValueConverter<AccessArea, string>
{
    public AccessAreaConverter()
        : base(area => area.ToString(), name => Read(name))
    {
    }

    public static AccessArea Read(string name) => name switch
    {
        "Requisitions" or "Releases" => AccessArea.MaterialTransfers,
        _ => Enum.Parse<AccessArea>(name),
    };
}
