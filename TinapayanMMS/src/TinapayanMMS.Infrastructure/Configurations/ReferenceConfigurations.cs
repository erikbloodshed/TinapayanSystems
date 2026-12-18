using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.Infrastructure.Configurations;

public sealed class UnitOfMeasureConfiguration : IEntityTypeConfiguration<UnitOfMeasure>
{
    public void Configure(EntityTypeBuilder<UnitOfMeasure> builder)
    {
        builder.ToTable("units_of_measure");
        builder.Property(u => u.Name).HasMaxLength(UnitOfMeasure.NameMaxLength);
        builder.HasIndex(u => u.Name).IsUnique();
        builder.Property(u => u.Abbreviation).HasMaxLength(UnitOfMeasure.AbbreviationMaxLength);
        builder.HasIndex(u => u.Abbreviation).IsUnique();
    }
}

public sealed class ItemCategoryConfiguration : IEntityTypeConfiguration<ItemCategory>
{
    public void Configure(EntityTypeBuilder<ItemCategory> builder)
    {
        builder.Property(c => c.Name).HasMaxLength(ItemCategory.NameMaxLength);
        builder.HasIndex(c => c.Name).IsUnique();
        builder.Property(c => c.CodeFormat).HasMaxLength(ItemCategory.CodeFormatMaxLength);
    }
}

public sealed class LocationConfiguration : IEntityTypeConfiguration<Location>
{
    /// <summary>The location a new database starts with, as its migration seeds it and a master reset puts it back.</summary>
    public static Location Warehouse() =>
        new() { Id = Location.WarehouseId, Name = "Warehouse", Address = string.Empty, IsActive = true, IsDefault = true };

    public void Configure(EntityTypeBuilder<Location> builder)
    {
        builder.Property(l => l.Name).HasMaxLength(Location.NameMaxLength);
        builder.HasIndex(l => l.Name).IsUnique();
        builder.Property(l => l.Address).HasMaxLength(Location.AddressMaxLength);
        builder.HasMany(l => l.Sublocations).WithOne().HasForeignKey(s => s.LocationId).OnDelete(DeleteBehavior.Cascade);
        builder.HasData(Warehouse());
    }
}

public sealed class DepartmentConfiguration : IEntityTypeConfiguration<Department>
{
    public void Configure(EntityTypeBuilder<Department> builder)
    {
        builder.Property(d => d.Name).HasMaxLength(Department.NameMaxLength);
        builder.HasIndex(d => d.Name).IsUnique();
    }
}

public sealed class TaxingSchemeConfiguration : IEntityTypeConfiguration<TaxingScheme>
{
    /// <summary>The schemes a new database starts with, as its migration seeds them and a master reset puts them back.</summary>
    public static TaxingScheme[] Seeds() =>
    [
        new() { Id = TaxingScheme.VatId, Name = "VAT", TaxName = "VAT", Rate = 12m, IsActive = true },
        new() { Id = TaxingScheme.NoTaxId, Name = "No Tax", TaxName = "Tax", Rate = 0m, IsActive = true },
    ];

    public void Configure(EntityTypeBuilder<TaxingScheme> builder)
    {
        builder.Property(t => t.Name).HasMaxLength(TaxingScheme.NameMaxLength);
        builder.HasIndex(t => t.Name).IsUnique();
        builder.Property(t => t.TaxName).HasMaxLength(TaxingScheme.TaxNameMaxLength);
        builder.ToTable(table => table.HasCheckConstraint("CK_TaxingSchemes_Rate", "rate BETWEEN 0 AND 100"));
        builder.HasData(Seeds());
    }
}

public sealed class SublocationConfiguration : IEntityTypeConfiguration<Sublocation>
{
    public void Configure(EntityTypeBuilder<Sublocation> builder)
    {
        builder.ToTable("sublocations");
        builder.Property(s => s.Name).HasMaxLength(Sublocation.NameMaxLength);
        builder.HasIndex(s => new { s.LocationId, s.Name }).IsUnique();
    }
}

public sealed class StoresSettingsConfiguration : IEntityTypeConfiguration<StoresSettings>
{
    public void Configure(EntityTypeBuilder<StoresSettings> builder)
    {
        builder.Property(s => s.Id).ValueGeneratedNever();

        // On for the row saved before they were added; always written, so an Add saving one off keeps it off.
        builder.Property(s => s.ReceivesLot).HasDefaultValue(true).ValueGeneratedNever();
        builder.Property(s => s.ReceivesExpiry).HasDefaultValue(true).ValueGeneratedNever();
        builder.Property(s => s.ReceivesSublocation).HasDefaultValue(true).ValueGeneratedNever();
        builder.Property(s => s.ReceivesTemperature).HasDefaultValue(true).ValueGeneratedNever();
        builder.ToTable(table => table.HasCheckConstraint("CK_StoresSettings_NearExpiryDays", "near_expiry_days BETWEEN 0 AND 365"));
    }
}

public sealed class SupplierConfiguration : IEntityTypeConfiguration<Supplier>
{
    public void Configure(EntityTypeBuilder<Supplier> builder)
    {
        builder.Property(s => s.Name).HasMaxLength(Supplier.NameMaxLength);
        builder.HasIndex(s => s.Name).IsUnique();
        builder.Property(s => s.ContactPerson).HasMaxLength(Supplier.ContactMaxLength);
        builder.Property(s => s.Phone).HasMaxLength(Supplier.PhoneMaxLength);
        builder.Property(s => s.Email).HasMaxLength(Supplier.EmailMaxLength);
        builder.Property(s => s.Address).HasMaxLength(Supplier.AddressMaxLength);
        builder.Property(s => s.Tin).HasMaxLength(Supplier.TinMaxLength);
        builder.Property(s => s.Terms).HasMaxLength(Supplier.TermsMaxLength);
        builder.Property(s => s.Remarks).HasMaxLength(Supplier.RemarksMaxLength);
        builder.HasOne<TaxingScheme>().WithMany().HasForeignKey(s => s.TaxingSchemeId).OnDelete(DeleteBehavior.Restrict);
        builder.ToTable(table => table.HasCheckConstraint("CK_Suppliers_LeadTimeDays", "lead_time_days IS NULL OR lead_time_days BETWEEN 0 AND 365"));
    }
}
