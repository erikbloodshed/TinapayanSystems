using Microsoft.EntityFrameworkCore;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Infrastructure.Upgrades;

/// <summary>
/// Adds the three kits a batch starts with, Main, Dry and Wet, in that order, to a database that has none, as the kits come
/// in. Added as rows rather than seeded by the migration (HasData), which would write their ids into the identity column
/// without moving its sequence on, so the first kit the shop added would be refused for an id already taken.
/// </summary>
internal static class KitsUpgrade
{
    public static async Task RunAsync(TinapayanRMSDbContext dbContext, CancellationToken cancellationToken)
    {
        if (await dbContext.Kits.AnyAsync(cancellationToken))
        {
            return;
        }

        dbContext.Kits.AddRange(
            new Kit { Name = "Main", SortOrder = 1 },
            new Kit { Name = "Dry", SortOrder = 2 },
            new Kit { Name = "Wet", SortOrder = 3 });
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
