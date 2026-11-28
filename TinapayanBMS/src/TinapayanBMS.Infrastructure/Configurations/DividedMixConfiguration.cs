using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Configurations;

/// <summary>One row for each mix whose division was saved, keyed by RMS's id for it; its xmin is the division's version.</summary>
public sealed class DividedMixConfiguration : IEntityTypeConfiguration<DividedMix>
{
    public void Configure(EntityTypeBuilder<DividedMix> builder)
    {
        builder.HasKey(m => m.RmsSubAssemblyId);
        builder.Property(m => m.RmsSubAssemblyId).ValueGeneratedNever();
        builder.Property(m => m.CachedName).HasMaxLength(MixLinePartConfiguration.CachedNameMaxLength).IsRequired();
        builder.Property(m => m.Version).IsRowVersion();
    }
}
