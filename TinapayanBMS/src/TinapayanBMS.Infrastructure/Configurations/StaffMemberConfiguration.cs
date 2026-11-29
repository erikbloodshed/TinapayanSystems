using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Configurations;

/// <summary>The staff (table <c>staff</c>): a name unique ignoring case, roles as flags, at least one.</summary>
public sealed class StaffMemberConfiguration : IEntityTypeConfiguration<StaffMember>
{
    public void Configure(EntityTypeBuilder<StaffMember> builder)
    {
        builder.ToTable("staff", t => t.HasCheckConstraint("ck_staff_roles", "roles > 0"));
        builder.Property(s => s.Name).HasMaxLength(StaffMember.NameMaxLength).IsRequired();
        builder.HasIndex(s => s.Name).IsUnique();
        builder.Property(s => s.Version).IsRowVersion();
    }
}
