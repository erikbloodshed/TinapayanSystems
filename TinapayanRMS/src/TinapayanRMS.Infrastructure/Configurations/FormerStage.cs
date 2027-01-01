using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace TinapayanRMS.Infrastructure.Configurations;

/// <summary>
/// The columns left of the stages products and folders had until 2027-01-01, Production or Innovation, when they became
/// ordinary folders (StagesToFoldersUpgrade). Nothing reads them but that upgrade, which runs after every migration and so
/// needs them there: a later version, once every database has had it, retires the upgrade and drops them. Until then each
/// row has the database's default, the same on all, which is also what a Recipe API built before reads.
/// </summary>
internal static class FormerStage
{
    /// <summary>The column's shadow property, on a product and a folder.</summary>
    public const string Column = "Stage";

    /// <summary>What every row holds from the upgrade on.</summary>
    public const string Stored = "Production";

    public static void HasFormerStage<TEntity>(this EntityTypeBuilder<TEntity> builder, string property = Column)
        where TEntity : class =>
        builder.Property<string>(property).HasMaxLength(30).IsRequired().HasDefaultValue(Stored);
}
