using AwesomeAssertions;
using AwesomeAssertions.Execution;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using TinapayanMMS.Infrastructure.Queries;

namespace TinapayanMMS.Infrastructure.Tests.Queries;

/// <summary>
/// A Dapper read fills only the columns it selects, so a property missing from Columns would read back as its
/// default without any error. These keep the lists in step with EF's model. No database: the model is built
/// from the configurations alone.
/// </summary>
public class ColumnsTests
{
    private static readonly IModel Model = CreateModel();

    private static IModel CreateModel()
    {
        using var dbContext = new TinapayanMMSDbContext(
            TinapayanMMSDbContext.CreateOptions("Host=unused"));
        return dbContext.GetService<IDesignTimeModel>().Model;
    }

    /// <summary>
    /// The entities a read can split on their id: every one keyed by an id. One keyed otherwise (FormSeries, by its series and
    /// year) is read and written through EF Core alone.
    /// </summary>
    private static IEnumerable<IEntityType> KeyedById =>
        Model.GetEntityTypes().Where(e => e.FindPrimaryKey()!.Properties is [{ Name: "Id" }]);

    [Test]
    public void Every_entity_keyed_by_its_id_has_a_column_list()
    {
        Columns.ByEntity.Keys.Should().BeEquivalentTo(KeyedById.Select(e => e.ClrType));
    }

    [Test]
    public void Each_column_list_is_exactly_its_entitys_columns_with_id_first()
    {
        using var scope = new AssertionScope();
        foreach (var entityType in KeyedById)
        {
            var table = StoreObjectIdentifier.Table(entityType.GetTableName()!, entityType.GetSchema());
            var columns = Columns.ByEntity.GetValueOrDefault(entityType.ClrType) ?? [];

            columns.Should().BeEquivalentTo(
                entityType.GetProperties().Select(p => p.GetColumnName(table)), $"Columns lists {entityType.ClrType.Name}'s columns");
            columns.FirstOrDefault().Should().Be("id", $"a multi-mapped read splits {entityType.ClrType.Name} on its id");
        }
    }
}
