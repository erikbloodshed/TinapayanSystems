using Microsoft.EntityFrameworkCore;

namespace TinapayanRMS.Infrastructure.Upgrades;

/// <summary>
/// Makes ordinary folders of the two stages products and folders were in until 2027-01-01: what was in Production is at
/// the top of the list, and what was in Innovation, its folders and the products loose there (deleted ones too, for their
/// restore), in a folder named Innovation there, numbered when Production had one of that name. With nothing in
/// Innovation, there's no such folder. Every row then holds the same stage (FormerStage), which nothing reads any more.
/// </summary>
internal static class StagesToFoldersUpgrade
{
    /// <summary>The folder's name, before any number.</summary>
    private const string Name = "Innovation";

    public static async Task RunAsync(TinapayanRMSDbContext dbContext, CancellationToken cancellationToken)
    {
        // One command, so it's made whole or not at all. Each part sees the rows as they were before it: the stage a folder or
        // product had, and the folders' names.
        await dbContext.Database.ExecuteSqlAsync(
            $"""
            WITH made AS (
                INSERT INTO product_folders (name, stage, parent_id)
                SELECT free.name, 'Production', NULL::integer
                FROM (
                    SELECT CASE WHEN n = 1 THEN {Name} ELSE {Name} || ' (' || n || ')' END AS name, n
                    FROM generate_series(1, (SELECT count(*) + 1 FROM product_folders)) AS n
                ) free
                WHERE (EXISTS (SELECT 1 FROM product_folders WHERE stage <> 'Production')
                        OR EXISTS (SELECT 1 FROM products WHERE stage <> 'Production' AND folder_id IS NULL))
                    AND NOT EXISTS (SELECT 1 FROM product_folders f WHERE f.stage = 'Production' AND f.parent_id IS NULL AND f.name = free.name)
                ORDER BY free.n
                LIMIT 1
                RETURNING id
            ), moved_folders AS (
                UPDATE product_folders
                SET parent_id = coalesce(parent_id, (SELECT id FROM made)), stage = 'Production'
                WHERE stage <> 'Production'
            ), moved_products AS (
                UPDATE products
                SET folder_id = coalesce(folder_id, (SELECT id FROM made)), stage = 'Production'
                WHERE stage <> 'Production'
            )
            UPDATE costing_defaults SET new_product_stage = 'Production' WHERE new_product_stage <> 'Production'
            """,
            cancellationToken);
    }
}
