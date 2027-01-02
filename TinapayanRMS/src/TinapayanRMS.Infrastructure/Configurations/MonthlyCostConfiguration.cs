using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Infrastructure.Configurations;

public sealed class MonthlyCostConfiguration : IEntityTypeConfiguration<MonthlyCost>
{
    public void Configure(EntityTypeBuilder<MonthlyCost> builder)
    {
        builder.HasIndex(c => c.Month).IsUnique();

        builder.ToTable(t =>
        {
            // MonthlyCostRules.EnsureValid's, as a backstop.
            t.HasCheckConstraint("CK_MonthlyCosts_Month", "EXTRACT(DAY FROM month) = 1");
            t.HasCheckConstraint(
                "CK_MonthlyCosts_Amounts",
                "(ingredients_used IS NULL OR ingredients_used >= 0) AND (labor_cost IS NULL OR labor_cost >= 0) "
                + "AND (overhead_cost IS NULL OR overhead_cost >= 0) AND (administrative_cost IS NULL OR administrative_cost >= 0)");
            t.HasCheckConstraint(
                "CK_MonthlyCosts_Included",
                "NOT is_included OR (ingredients_used IS NOT NULL AND ingredients_used > 0 AND labor_cost IS NOT NULL "
                + "AND overhead_cost IS NOT NULL AND administrative_cost IS NOT NULL)");
        });
    }
}
