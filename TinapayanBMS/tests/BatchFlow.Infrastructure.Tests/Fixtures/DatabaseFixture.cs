using BatchFlow.Tests.Common.Fixtures;

namespace BatchFlow.Infrastructure.Tests.Fixtures;

/// <summary>This project's own test database: see <see cref="DatabaseFixtureBase"/>.</summary>
public sealed class DatabaseFixture() : DatabaseFixtureBase("batchflow_test_infrastructure");
