using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Configurations;

public sealed class ComponentGroupConfiguration : IEntityTypeConfiguration<ComponentGroup>
{
    public void Configure(EntityTypeBuilder<ComponentGroup> builder)
    {
        builder.Property(g => g.Name).HasMaxLength(ComponentGroup.NameMaxLength).IsRequired();
        builder.HasIndex(g => g.Name).IsUnique();
        builder.Property(g => g.Version).IsRowVersion();
        builder.ToTable(t => t.HasCheckConstraint("ck_component_groups_use_by_hours", "use_by_hours IS NULL OR use_by_hours > 0"));

        // The three a bakery starts with (the user's examples). Each can be renamed or deleted like one added later.
        builder.HasData(
            new ComponentGroup { Id = 1, Name = "Main", SortOrder = 1 },
            new ComponentGroup { Id = 2, Name = "Dry", SortOrder = 2 },
            new ComponentGroup { Id = 3, Name = "Wet", SortOrder = 3 });
    }
}
