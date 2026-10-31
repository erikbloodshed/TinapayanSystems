using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanPreweigh.Domain.Entities;

namespace TinapayanPreweigh.Infrastructure.Configurations;

public sealed class RecipeMixConfiguration : IEntityTypeConfiguration<RecipeMix>
{
    public void Configure(EntityTypeBuilder<RecipeMix> builder)
    {
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.Name).HasMaxLength(Pack.NameMaxLength).IsRequired();
        builder.Property(m => m.RoleName).HasMaxLength(Pack.NameMaxLength).IsRequired();
        builder.Property(m => m.OwnerProduct).HasMaxLength(Pack.NameMaxLength);

        builder.HasMany(m => m.Lines).WithOne().HasForeignKey(l => l.MixId).OnDelete(DeleteBehavior.Cascade);
    }
}
