using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Infrastructure.Configurations;

public sealed class RawMaterialUnitConfiguration : IEntityTypeConfiguration<RawMaterialUnit>
{
    public void Configure(EntityTypeBuilder<RawMaterialUnit> builder)
    {
        // A retired alternative unit (RawMaterialUnit), kept until the table is dropped: a price in it was divided by this.
        builder.ToTable(t => t.HasCheckConstraint("CK_RawMaterialUnits_BaseUnitsPerUnit", "base_units_per_unit > 0"));

        // Deleting the material takes its own units with it.
        builder.HasOne(u => u.RawMaterial)
            .WithMany()
            .HasForeignKey(u => u.RawMaterialId)
            .OnDelete(DeleteBehavior.Cascade);

        // The key refuses to delete a unit of measure an old alternative unit names: UnitOfMeasureRepository.DeleteAsync
        // deletes those units first, as no screen can take one out.
        builder.HasOne(u => u.UnitOfMeasure)
            .WithMany()
            .HasForeignKey(u => u.UnitOfMeasureId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(u => u.Description).HasMaxLength(200);

        builder.HasIndex(u => new { u.RawMaterialId, u.UnitOfMeasureId }).IsUnique();
    }
}
