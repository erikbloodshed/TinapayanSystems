using AwesomeAssertions;
using TinapayanMMS.Client;
using TinapayanMMS.UseCases;
using TinapayanMMS.UseCases.Accounts;

namespace TinapayanMMS.Server.Tests;

/// <summary>
/// The wire's contract (docs/adr/0002, ADR 0013): every use case the screens can hold is implemented on the server, inside
/// UseCases and internal, and in TinapayanMMS.Client over HTTPS. Each method's round trip is the wire tests' to check.
/// </summary>
public class ContractTests
{
    /// <summary>
    /// What UseCases holds that the screens never call: the request's user, which the server sets, and the live changes'
    /// two ends (docs/adr/0005), the server's feed and the app's notices.
    /// </summary>
    private static readonly HashSet<Type> NotUseCases = [typeof(ICurrentUser), typeof(UseCases.Changes.IChangeFeed), typeof(UseCases.Changes.IChangeNotices),
        // Another app's, with its key (docs/adr/0038): TinapayanBMS's own client calls it.
        typeof(UseCases.Production.IProductionDesk), typeof(UseCases.Production.ICurrentApp),
        // TinapayanRMS's (docs/adr/0039).
        typeof(UseCases.Prices.IPriceList)];

    // An open generic (ILookupTableEditor<T>) is the shape several use cases share, which no screen can hold: each named
    // one built on it is checked instead.
    private static IEnumerable<Type> UseCaseInterfaces =>
        typeof(UseCaseRegistration).Assembly.GetExportedTypes().Where(type => type.IsInterface && !type.IsGenericTypeDefinition && !NotUseCases.Contains(type));

    [Test]
    public void Every_use_case_has_an_internal_implementation_on_the_server()
    {
        var missing = UseCaseInterfaces
            .Where(contract => !typeof(UseCaseRegistration).Assembly.GetTypes().Any(type => type is { IsClass: true, IsPublic: false } && contract.IsAssignableFrom(type)))
            .Select(contract => contract.Name);

        missing.Should().BeEmpty();
    }

    [Test]
    public void Every_use_case_has_a_client()
    {
        var missing = UseCaseInterfaces
            .Where(contract => !typeof(ClientRegistration).Assembly.GetTypes().Any(type => type.IsClass && contract.IsAssignableFrom(type)))
            .Select(contract => contract.Name);

        missing.Should().BeEmpty();
    }

    [Test]
    public void No_implementation_of_a_use_case_is_public()
    {
        typeof(UseCaseRegistration).Assembly.GetExportedTypes()
            .Where(type => type.IsClass && UseCaseInterfaces.Any(contract => contract.IsAssignableFrom(type)))
            .Select(type => type.Name)
            .Should().BeEmpty("the app must not be able to run one (docs/adr/0010)");
    }
}
