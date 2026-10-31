using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanPreweigh.Domain.Entities;

namespace TinapayanPreweigh.Infrastructure.Configurations;

/// <summary>
/// One assignment for each category, ingredient and mix line at most (a unique index per scope), each with only the ids its
/// scope takes (a check constraint). A group can't be deleted while anything is assigned to it (Restrict).
/// </summary>
public sealed class GroupAssignmentConfiguration : IEntityTypeConfiguration<GroupAssignment>
{
    public const int CachedNameMaxLength = 300;

    public void Configure(EntityTypeBuilder<GroupAssignment> builder)
    {
        builder.Property(a => a.Scope).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.CachedName).HasMaxLength(CachedNameMaxLength).IsRequired();

        builder.HasOne(a => a.Group).WithMany().HasForeignKey(a => a.GroupId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(a => a.RmsCategoryId).IsUnique().HasFilter("scope = 'Category'").HasDatabaseName("ix_group_assignments_category");
        builder.HasIndex(a => a.RmsIngredientId).IsUnique().HasFilter("scope = 'Ingredient'").HasDatabaseName("ix_group_assignments_ingredient");
        builder.HasIndex(a => new { a.RmsSubAssemblyId, a.RmsIngredientId }).IsUnique().HasFilter("scope = 'MixLine'")
            .HasDatabaseName("ix_group_assignments_mix_line");

        builder.ToTable(t => t.HasCheckConstraint(
            "ck_group_assignments_scope_ids",
            """
            (scope = 'Category' AND rms_category_id IS NOT NULL AND rms_ingredient_id IS NULL AND rms_sub_assembly_id IS NULL)
            OR (scope = 'Ingredient' AND rms_category_id IS NULL AND rms_ingredient_id IS NOT NULL AND rms_sub_assembly_id IS NULL)
            OR (scope = 'MixLine' AND rms_category_id IS NULL AND rms_ingredient_id IS NOT NULL AND rms_sub_assembly_id IS NOT NULL)
            """));
    }
}
