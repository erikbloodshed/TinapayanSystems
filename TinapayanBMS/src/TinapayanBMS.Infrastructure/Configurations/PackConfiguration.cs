using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Configurations;

/// <summary>
/// A pack's group is SetNull, so deleting a group leaves its packs with the name they were weighed under. Its Version is
/// PostgreSQL's xmin, so a status change saved over another PC's is refused (IPackRepository.SetStatusAsync).
/// </summary>
public sealed class PackConfiguration : IEntityTypeConfiguration<Pack>
{
    public void Configure(EntityTypeBuilder<Pack> builder)
    {
        builder.Property(p => p.MixName).HasMaxLength(Pack.NameMaxLength).IsRequired();
        builder.Property(p => p.RoleName).HasMaxLength(Pack.NameMaxLength).IsRequired();
        builder.Property(p => p.GroupName).HasMaxLength(ComponentGroup.NameMaxLength).IsRequired();
        builder.Property(p => p.DiscardReason).HasMaxLength(Pack.DiscardReasonMaxLength);
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.Version).IsRowVersion();

        builder.HasOne(p => p.Group).WithMany().HasForeignKey(p => p.GroupId).OnDelete(DeleteBehavior.SetNull);
        builder.HasMany(p => p.Lines).WithOne().HasForeignKey(l => l.PackId).OnDelete(DeleteBehavior.Cascade);

        // The Packs screen reads by status, the packs on hand most of all.
        builder.HasIndex(p => p.Status);
        builder.HasOne(p => p.BatchSheet).WithMany().HasForeignKey(p => p.BatchSheetId).OnDelete(DeleteBehavior.SetNull);
        builder.Property(p => p.WeighedBy).HasMaxLength(StaffMember.NameMaxLength);
        builder.Property(p => p.RecipeFingerprint).HasMaxLength(MixFingerprints.Length);

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_packs_batch_fraction", "batch_fraction > 0 AND batch_fraction <= 1");
            t.HasCheckConstraint("ck_packs_batch_number", "batch_number > 0");
            t.HasCheckConstraint("ck_packs_closed_at", "(status = 'OnHand') = (closed_at IS NULL)");
            t.HasCheckConstraint("ck_packs_discard_reason", "(status = 'Discarded') = (discard_reason IS NOT NULL)");
        });
    }
}
