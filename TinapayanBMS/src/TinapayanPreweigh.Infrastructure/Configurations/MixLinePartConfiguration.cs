using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanPreweigh.Domain.Entities;

namespace TinapayanPreweigh.Infrastructure.Configurations;

/// <summary>
/// A line has one part per group at most, and one part taking the rest at most (a filtered unique index); a part's grams,
/// when it has them, are above 0. A group can't be deleted while a part is in it (Restrict).
/// </summary>
public sealed class MixLinePartConfiguration : IEntityTypeConfiguration<MixLinePart>
{
    public const int CachedNameMaxLength = 300;

    public void Configure(EntityTypeBuilder<MixLinePart> builder)
    {
        builder.Property(p => p.Grams).HasPrecision(18, 4);
        builder.Property(p => p.CachedName).HasMaxLength(CachedNameMaxLength).IsRequired();

        builder.HasOne(p => p.Group).WithMany().HasForeignKey(p => p.GroupId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(p => new { p.RmsSubAssemblyId, p.RmsIngredientId, p.GroupId }).IsUnique().HasDatabaseName("ix_mix_line_parts_line_group");
        builder.HasIndex(p => new { p.RmsSubAssemblyId, p.RmsIngredientId }).IsUnique().HasFilter("grams IS NULL")
            .HasDatabaseName("ix_mix_line_parts_rest");

        builder.ToTable(t => t.HasCheckConstraint("ck_mix_line_parts_grams", "grams IS NULL OR grams > 0"));
    }
}
