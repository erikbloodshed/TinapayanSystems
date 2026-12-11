using Microsoft.EntityFrameworkCore;

namespace TinapayanSMS.Infrastructure.Repositories;

/// <summary>
/// Adds to product_categories every category the products are in that it lacks: run as the migrations are applied
/// (TinapayanSMSDbContext.Configure's seeding), so a database from before the categories had a table of their own, or a
/// backup of one restored, has them all. After that, a product's save adds its own (ProductRepository). A database
/// migrated only as far as an update before the table's has nothing to fill in.
/// </summary>
public static class ProductCategoryBackfill
{
    public static void Run(DbContext dbContext)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        if (dbContext.Database.SqlQuery<bool>(TableExists()).Single())
        {
            dbContext.Database.ExecuteSql(Insert());
        }
    }

    public static async Task RunAsync(DbContext dbContext, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        if (await dbContext.Database.SqlQuery<bool>(TableExists()).SingleAsync(cancellationToken))
        {
            await dbContext.Database.ExecuteSqlAsync(Insert(), cancellationToken);
        }
    }

    private static FormattableString TableExists() => $"SELECT to_regclass('product_categories') IS NOT NULL AS \"Value\"";

    // A name already there in another case conflicts on the case-insensitive unique index, and is left as it is.
    private static FormattableString Insert() =>
        $"INSERT INTO product_categories (name) SELECT DISTINCT btrim(category) FROM products WHERE btrim(category) <> '' ON CONFLICT DO NOTHING";
}
