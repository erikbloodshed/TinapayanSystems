using AwesomeAssertions;

namespace TinapayanMMS.Infrastructure.Tests.CompiledModels;

/// <summary>
/// Every table is named in the plural, snake_case (receipt_lines, not receipt_line). An entity with no DbSet of its own
/// takes its class's name unless its configuration names the table, which three lines' tables and the sublocations once
/// did. No database.
/// </summary>
public class TableNamesTests
{
    [Test]
    public void Every_table_is_named_in_the_plural()
    {
        using var dbContext = new TinapayanMMSDbContext(TinapayanMMSDbContext.CreateOptions("Host=unused"));

        var singular = dbContext.Model.GetEntityTypes()
            .Select(e => Microsoft.EntityFrameworkCore.RelationalEntityTypeExtensions.GetTableName(e))
            .OfType<string>()
            // Plural in some word: receipt_lines, units_of_measure.
            .Where(name => !name.Split('_').Any(word => word.EndsWith('s')))
            .ToList();

        singular.Should().BeEmpty("a table holds many rows, and its name says so");
    }
}
