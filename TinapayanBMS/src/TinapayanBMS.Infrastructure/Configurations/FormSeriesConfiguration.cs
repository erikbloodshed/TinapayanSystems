using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Configurations;

/// <summary>A form's numbers, a row a series a year.</summary>
public sealed class FormSeriesConfiguration : IEntityTypeConfiguration<FormSeries>
{
    public void Configure(EntityTypeBuilder<FormSeries> builder)
    {
        builder.HasKey(s => new { s.Series, s.Year });
        builder.Property(s => s.Series).HasMaxLength(FormSeries.SeriesMaxLength);
        builder.ToTable(t => t.HasCheckConstraint("ck_form_series_next", "next >= 1"));
    }
}
