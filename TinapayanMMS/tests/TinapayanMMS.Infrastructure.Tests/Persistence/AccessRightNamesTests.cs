using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Infrastructure.Repositories;
using TinapayanMMS.Infrastructure.Tests.Fixtures;
using TinapayanMMS.Tests.Common.Fixtures;

namespace TinapayanMMS.Infrastructure.Tests.Persistence;

/// <summary>
/// A user's rights kept under the areas Material Transfers took the place of (docs/adr/0050): Requisitions and Releases
/// read as Material Transfers, together, with no migration touching them.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class AccessRightNamesTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public async Task Rights_kept_for_requisitions_and_releases_read_as_one_right_to_material_transfers()
    {
        var ben = await SeedUserAsync("ben", rights: [Right(AccessArea.Items)]);
        await using (var dbContext = CreateDbContext())
        {
            await dbContext.Database.ExecuteSqlAsync(
                $"INSERT INTO user_access_rights (user_id, area, can_view, can_edit) VALUES ({ben.Id}, 'Requisitions', TRUE, FALSE), ({ben.Id}, 'Releases', TRUE, TRUE)",
                Cancellation);
        }

        var read = (await new UserRepository(CreateDbContextFactory()).FindAsync(ben.Id, Cancellation))!;

        read.Rights.Select(r => r.Area).Should().BeEquivalentTo([AccessArea.Items, AccessArea.MaterialTransfers, AccessArea.MaterialTransfers]);
        (AccessRules.CanView(read, AccessArea.MaterialTransfers), AccessRules.CanEdit(read, AccessArea.MaterialTransfers))
            .Should().Be((true, true), "the rows are taken together, the Releases row's Edit with them");
        AccessRules.Normalize(read.Rights).Select(r => (r.Area, r.CanView, r.CanEdit))
            .Should().Equal((AccessArea.Items, true, false), (AccessArea.MaterialTransfers, true, true));
    }
}
