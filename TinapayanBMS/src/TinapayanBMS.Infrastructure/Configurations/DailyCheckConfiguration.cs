using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Configurations;

public sealed class DailyCheckConfiguration : IEntityTypeConfiguration<DailyCheck>
{
    public void Configure(EntityTypeBuilder<DailyCheck> builder)
    {
        builder.Property(c => c.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.Equipment).HasMaxLength(DailyCheck.TextMaxLength).IsRequired();
        builder.Property(c => c.ActionTaken).HasMaxLength(DailyCheck.TextMaxLength);
        builder.Property(c => c.CheckedBy).HasMaxLength(StaffMember.NameMaxLength).IsRequired();
        builder.HasIndex(c => c.Day);
    }
}

/// <summary>A day's review: one at most a day.</summary>
public sealed class DailyCheckReviewConfiguration : IEntityTypeConfiguration<DailyCheckReview>
{
    public void Configure(EntityTypeBuilder<DailyCheckReview> builder)
    {
        builder.HasKey(r => r.Day);
        builder.Property(r => r.ReviewedBy).HasMaxLength(StaffMember.NameMaxLength).IsRequired();
    }
}
