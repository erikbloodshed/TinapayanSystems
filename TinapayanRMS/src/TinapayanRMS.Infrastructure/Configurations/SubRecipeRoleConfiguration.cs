using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Infrastructure.Configurations;

public sealed class SubRecipeRoleConfiguration : IEntityTypeConfiguration<SubRecipeRole>
{
    public void Configure(EntityTypeBuilder<SubRecipeRole> builder)
    {
        builder.Property(r => r.Name).HasMaxLength(100).IsRequired();
        builder.HasIndex(r => r.Name).IsUnique();

        builder.HasData(
            new SubRecipeRole { Id = 1, Name = "Dough", SortOrder = 1 },
            new SubRecipeRole { Id = 2, Name = "Filling", SortOrder = 2 },
            new SubRecipeRole { Id = 3, Name = "Topping", SortOrder = 3 },
            new SubRecipeRole { Id = 4, Name = "Inclusion", SortOrder = 4 },
            new SubRecipeRole { Id = 5, Name = "Finishing", SortOrder = 5 },
            new SubRecipeRole { Id = 6, Name = "Packaging", SortOrder = 6, IsPackaging = true });
    }
}
