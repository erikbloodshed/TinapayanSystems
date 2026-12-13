using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.Infrastructure.Configurations;

public sealed class AppKeyConfiguration : IEntityTypeConfiguration<AppKey>
{
    public void Configure(EntityTypeBuilder<AppKey> builder)
    {
        builder.ToTable("app_keys", table => table.HasCheckConstraint("CK_AppKeys_Opens", "opens = 1 OR (opens = 0 AND user_id IS NOT NULL AND department_id IS NOT NULL)"));
        builder.Property(k => k.Name).HasMaxLength(AppKey.NameMaxLength);
        builder.HasIndex(k => k.KeyHash).IsUnique();
        builder.HasOne(k => k.User).WithMany().HasForeignKey(k => k.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Department>().WithMany().HasForeignKey(k => k.DepartmentId).OnDelete(DeleteBehavior.Restrict);
    }
}
