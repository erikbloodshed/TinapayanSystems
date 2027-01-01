using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanSMS.ApplicationCore.Rules;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;

namespace TinapayanSMS.Infrastructure.Configurations;

public sealed class PrintSettingsConfiguration : IEntityTypeConfiguration<PrintSettings>
{
    public void Configure(EntityTypeBuilder<PrintSettings> builder)
    {
        // A settings record, not a list: the one row always has Id 1, so it's never an identity.
        builder.Property(s => s.Id).ValueGeneratedNever();

        // Stored by name, as RawMaterial.Type is. Each choice's first is the enum's default, so EF always writes it.
        builder.Property(s => s.PaperSize).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(s => s.Orientation).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(s => s.Margins).HasConversion<string>().HasMaxLength(20).IsRequired();

        // Normal for the row saved before it was; Normal is the enum's default too, so leaving it to the database writes
        // the same.
        builder.Property(s => s.TypeSize)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired()
            .HasDefaultValue(PrintTypeSize.Normal);

        builder.Property(s => s.BusinessName).HasMaxLength(PrintRules.MaxBusinessNameLength);
        builder.Property(s => s.BusinessAddress).HasMaxLength(PrintRules.MaxBusinessAddressLength);
        builder.Property(s => s.FooterNote).HasMaxLength(PrintRules.MaxFooterNoteLength);
        builder.Property(s => s.LogoContentType).HasMaxLength(30);

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_print_settings_one_row", $"id = {PrintSettings.SingletonId}");

            // Backstops for PrintRules.EnsureValid.
            t.HasCheckConstraint("ck_print_settings_paper_size", "paper_size IN ('A4', 'Letter', 'LongBond', 'Legal')");
            t.HasCheckConstraint("ck_print_settings_orientation", "orientation IN ('Portrait', 'Landscape')");
            t.HasCheckConstraint("ck_print_settings_margins", "margins IN ('Normal', 'Narrow', 'Wide')");
            t.HasCheckConstraint("ck_print_settings_type_size", "type_size IN ('Normal', 'Compact', 'Large')");

            // A logo is a picture with its type, or neither, and no bigger than PrintRules.MaxLogoBytes. The type's IS NOT
            // NULL is needed: a NULL type's IN would be NULL, which a check lets through.
            t.HasCheckConstraint(
                "ck_print_settings_logo_whole",
                "(logo IS NULL AND logo_content_type IS NULL) OR (logo IS NOT NULL AND logo_content_type IS NOT NULL AND logo_content_type IN ('image/png', 'image/jpeg'))");
            t.HasCheckConstraint("ck_print_settings_logo_size", $"logo IS NULL OR octet_length(logo) <= {PrintRules.MaxLogoBytes}");
        });
    }
}
