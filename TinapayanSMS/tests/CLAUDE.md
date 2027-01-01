# Tests

Loaded when working under `tests/`. The root `CLAUDE.md` has the commands that run them. Set up as TinapayanRMS's and
TinapayanBMS's tests are (`../TinapayanRMS/tests/CLAUDE.md`): when in doubt, see how they do it.

Tests (TUnit, AwesomeAssertions) use a real database.

- There is one test project per src project, but Domain's and Maui's:
  - `ApplicationCore.Tests`: the rules (`SalesOrderRules` above all), with no database.
  - `Infrastructure.Tests`: the repositories, the compiled model, the backups and the updater, the view state and
    `installation.ini`.
  - `SalesOrderApi.Tests`: the Sales Order API through the host `Program` builds, served in memory (`UseTestServer`).
  - `Presentation.Tests`: the screen states, on their own database.
  - `Components.Tests`: the DI wiring, the page's list of Syncfusion scripts, the Vim keys' C#, the components rendered
    with bUnit, and the architecture's rules in `Architecture/`, with no database and no MAUI.
  - `Tinapayan.Shared.PageScripts.Tests`, in `../../Shared/tests`: the page's own scripts (`app.js`, `vim.js`) in headless Edge.

  They share their fixtures through `tests/TinapayanSMS.Tests.Common`, a plain library.
- **Each database-backed project runs against its own database** on the PostgreSQL server, never the dev
  `tinapayansms` one: `tinapayansms_test_infrastructure`, `tinapayansms_test_salesorderapi` and
  `tinapayansms_test_presentation`.
  - `dotnet test --solution` runs the projects side by side, so they can't share one.
  - Respawn resets it before each test, with a DELETE of each table. A test adds the data it needs:
    `PersistenceTestBase.AddBusinessAsync` gives the business's own (Pandesal PAN-001 at ₱5 as RMS product 1, Ensaymada PAS-001
    at ₱35, the business Kainan sa Kanto C-0001 at 1% EWT with Pandesal at ₱4.50, and Nena Cruz C-0002, a Senior Citizen
    with card SC-12345), and `AddProductAsync` and `AddCustomerAsync` one of each.
  - Nothing is mocked: TinapayanSMS calls no other app. TinapayanBMS's side of the link is tested in BMS, with a
    `FakeSmsOrderSource` and answers written as this API writes them.
- **Database test classes inherit `PersistenceTestBase` from `Tests.Common`.** Each concrete class must also carry two
  attributes, `DatabaseFixture` and `DatabaseCollection` being defined in each project's own `Fixtures/`:
  - `[NotInParallel(DatabaseCollection.Name)]`, without which its tests run side by side against one database;
  - `[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]`, without which
    TUnit can't construct it.
- **A test that backs up or restores a whole database makes one of its own** (`ThrowawayDatabase`, migrated, and dropped
  after), never the project's shared one, which a restore would put everyone out of. `TestDbContextFactory` is a context
  factory on any connection string. Their data goes in a table a new database has empty, such as `products`.
- **A screen state is driven as the window drives it** (`Presentation.Tests`): the test's body runs in
  `UiThread.RunAsync`, one thing at a time as the window's UI thread does, and waits for what the screen started in
  the background with `Settle.UntilAsync` (or `WhenIdleAsync`), never with a delay.
- **A component is rendered over the app's own registrations** (`Components.Tests`): `AppServices.NewContext()`, whose
  connection string is never opened, with the view state in memory and the window stood in for (`FakeAppWindow`).
- **TUnit runs every test in parallel, a class's own tests included**, unless a `[NotInParallel]` key holds them apart.
  - A test that shares state with another test needs one.
  - Each test gets a new instance of its class, made on one thread and often run on another: set a thread's state (a
    synchronization context) in the test, not the constructor.
- **Data for a test that takes several sets** comes from a `[MethodDataSource]` method, a `[Arguments]` attribute only
  for whole numbers, strings and enums.
  - A decimal is an `m` literal in that method, never a double an attribute would carry, as since .NET 11 a double
    turned into a decimal keeps its binary noise.
  - A set holding an array, or anything else a test could change, comes through a `Func<…>`, so no two tests share it
    (TUnit0046).
- **A money test names the rule it checks** (12% VAT in the price, the SC/PWD discount on the price without VAT, EWT
  on the sale net of VAT) and gives its figures to the centavo, worked out by hand in a comment where they aren't plain.
- **Filtering**: `--treenode-filter "/assembly/namespace/class/test"`, for example `"/*/*/SalesOrderRulesTests/*"`.
  VSTest's `--filter` doesn't work on Microsoft.Testing.Platform.
