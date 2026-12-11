using System.Diagnostics.CodeAnalysis;

namespace TinapayanBMS.Infrastructure.Tests.Fixtures;

/// <summary>
/// The collection a database test class goes in, with this project's database (DatabaseFixtureBase). A class names it
/// twice, as the key of both:
/// <code>
/// [NotInParallel(DatabaseCollection.Name)]
/// [ClassDataSource&lt;DatabaseFixture&gt;(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
/// </code>
/// NotInParallel keeps the collection's tests from running at once, and the keyed ClassDataSource hands them the one
/// fixture, and so the one database, TUnit makes for that key. One collection is enough for this project's tests: should
/// they get slow, split them into collections of their own databases, as TinapayanRMS's A to D.
/// </summary>
[SuppressMessage("Naming", "CA1711", Justification = "Named for the collections it names.")]
public static class DatabaseCollection
{
    public const string Name = "Database";
}
