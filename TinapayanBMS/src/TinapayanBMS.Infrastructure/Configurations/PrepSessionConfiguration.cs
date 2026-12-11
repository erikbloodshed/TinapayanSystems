using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Configurations;

public sealed class PrepSessionConfiguration : IEntityTypeConfiguration<PrepSession>
{
    public void Configure(EntityTypeBuilder<PrepSession> builder)
    {
        builder.Property(s => s.Source).HasConversion<string>().HasMaxLength(20);
        builder.Property(s => s.SourceDescription).HasMaxLength(PrepSession.SourceDescriptionMaxLength).IsRequired();
        builder.HasMany(s => s.Packs).WithOne(p => p.PrepSession).HasForeignKey(p => p.PrepSessionId).OnDelete(DeleteBehavior.Cascade);
    }
}
