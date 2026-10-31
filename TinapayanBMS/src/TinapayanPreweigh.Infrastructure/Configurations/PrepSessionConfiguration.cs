using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanPreweigh.Domain.Entities;

namespace TinapayanPreweigh.Infrastructure.Configurations;

public sealed class PrepSessionConfiguration : IEntityTypeConfiguration<PrepSession>
{
    public const int SourceDescriptionMaxLength = 300;

    public void Configure(EntityTypeBuilder<PrepSession> builder)
    {
        builder.Property(s => s.Source).HasConversion<string>().HasMaxLength(20);
        builder.Property(s => s.SourceDescription).HasMaxLength(SourceDescriptionMaxLength).IsRequired();
        builder.HasMany(s => s.Packs).WithOne(p => p.PrepSession).HasForeignKey(p => p.PrepSessionId).OnDelete(DeleteBehavior.Cascade);
    }
}
