using TinapayanMMS.Tests.Common.Fixtures;

namespace TinapayanMMS.UseCases.Tests.Fixtures;

/// <summary>UseCases.Tests' own database.</summary>
public sealed class DatabaseFixture() : DatabaseFixtureBase("tinapayanmms_test_usecases");

/// <summary>The key UseCases.Tests' database classes share, so they run one at a time against it.</summary>
internal static class DatabaseCollection
{
    public const string Name = "Database";
}
