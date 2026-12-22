using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Core.Services;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Infrastructure;
using TinapayanMMS.Infrastructure.Services;
using TinapayanMMS.UseCases;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Changes;
using TinapayanMMS.UseCases.Purchasing;

namespace TinapayanMMS.Tests.Common.Fixtures;

/// <summary>
/// A test on the project's own database (tests/CLAUDE.md): reset before each test, with ways to reach it the app's own way.
/// Each concrete class carries [NotInParallel(DatabaseCollection.Name)] and a keyed [ClassDataSource&lt;DatabaseFixture&gt;].
/// </summary>
public abstract class PersistenceTestBase(DatabaseFixtureBase fixture)
{
    /// <summary>The password every test user is given.</summary>
    public const string TestPassword = "correct horse";

    protected static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    protected string ConnectionString => fixture.ConnectionString;

    [Before(Test)]
    public Task ResetDatabaseAsync() => fixture.ResetAsync();

    protected TinapayanMMSDbContext CreateDbContext() => new(TinapayanMMSDbContext.CreateOptions(fixture.ConnectionString));

    protected IDbContextFactory<TinapayanMMSDbContext> CreateDbContextFactory(TimeProvider? clock = null) =>
        new SharedTransactionDbContextFactory(fixture.ConnectionString, clock);

    protected IUnitOfWork CreateUnitOfWork() => new SharedTransactionDbContextFactory(fixture.ConnectionString);

    /// <summary>A user saved straight to the database, with <see cref="TestPassword"/> and the rights given.</summary>
    protected async Task<User> SeedUserAsync(string userName, bool isAdministrator = false, bool isActive = true, params UserAccessRight[] rights)
    {
        var (hash, salt, iterations) = AccountPasswordRules.Hash(TestPassword);
        var user = new User
        {
            UserName = userName,
            FullName = $"{userName} (test)",
            PasswordHash = hash,
            PasswordSalt = salt,
            PasswordIterations = iterations,
            IsAdministrator = isAdministrator,
            IsActive = isActive,
            Rights = AccessRules.Normalize(rights),
        };
        await using var dbContext = CreateDbContext();
        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync(Cancellation);
        return user;
    }

    /// <summary>A supplier's last price for an item, as an order would have left it (docs/adr/0052), saved straight to the database, dated today.</summary>
    protected async Task SeedSupplierPriceAsync(int itemId, int supplierId, decimal? price, VatType? vat = null)
    {
        await using var dbContext = CreateDbContext();
        dbContext.Set<SupplierItem>().Add(new SupplierItem
        {
            ItemId = itemId, SupplierId = supplierId, LastPrice = price, VatType = vat, PricedOn = price is null ? null : DateOnly.FromDateTime(DateTime.Now),
        });
        await dbContext.SaveChangesAsync(Cancellation);
    }

    /// <summary>A department saved straight to the database (docs/adr/0026); its id.</summary>
    protected async Task<int> SeedDepartmentAsync(string name, bool isActive = true)
    {
        var department = new Department { Name = name, IsActive = isActive };
        await using var dbContext = CreateDbContext();
        dbContext.Departments.Add(department);
        await dbContext.SaveChangesAsync(Cancellation);
        return department.Id;
    }

    /// <summary>
    /// Brings <paramref name="lines"/> into stock as goods come in on a purchase order's Receive tab (docs/adr/0045): an
    /// order placed with <paramref name="supplierId"/> for them, a line a line, is put straight into the database (what the
    /// Purchase tab does isn't what's tested), and <paramref name="receiving"/> saves them on it, which settles the stock.
    /// The order's number, which carries every movement.
    /// </summary>
    protected async Task<string> ReceiveOnAnOrderAsync(
        IPurchaseOrderStockEditor receiving, int supplierId, DateOnly receivedOn, params ReceivedLineDetail[] lines)
    {
        ArgumentNullException.ThrowIfNull(receiving);
        ArgumentNullException.ThrowIfNull(lines);
        var order = new PurchaseOrder
        {
            Number = $"PO-TEST-{Guid.NewGuid():N}"[..20],
            Status = PurchaseOrderStatus.Placed,
            OrderedOn = receivedOn,
            SupplierId = supplierId,
        };
        await using (var dbContext = CreateDbContext())
        {
            order.CreatedByUserId = await dbContext.Users.Select(u => u.Id).FirstAsync(Cancellation);
            var items = await dbContext.Items.ToDictionaryAsync(i => i.Id, Cancellation);
            order.Lines = [.. lines.Select((l, i) =>
            {
                var factor = ReceivingFactor(items[l.ItemId], l.UnitId);
                return new PurchaseOrderLine
                {
                    SortOrder = i + 1, ItemId = l.ItemId, UnitId = l.UnitId, UomFactor = factor, Quantity = l.Quantity,
                    StandardQuantity = UnitConversionRules.ToStandard(l.Quantity, factor),
                };
            })];
            dbContext.PurchaseOrders.Add(order);
            await dbContext.SaveChangesAsync(Cancellation);
        }

        var onOrder = lines.Select((l, i) => l with { PurchaseOrderLineId = order.Lines[i].Id, ReceivedOn = receivedOn }).ToList();
        await receiving.SaveAsync(new PurchaseOrderStockRequest(order.Id, onOrder, order.UpdatedAt), Cancellation);
        return order.Number;
    }

    /// <summary>A line of what came in, as the Receive tab sends it: its order line and day are filled in as it's saved.</summary>
    protected static ReceivedLineDetail Came(
        int itemId, int unitId, decimal quantity, int locationId = Location.WarehouseId,
        string sublocation = "", string? reference = null) =>
        new(0, 0, itemId, unitId, quantity, locationId, sublocation, default, reference);

    // How many standard units one of the item's unit is: its purchasing or issuing unit's factor, else 1.
    private static decimal ReceivingFactor(Item item, int unitId) =>
        unitId == item.PurchasingUnitId ? item.PurchasingFactor ?? 1m : unitId == item.IssuingUnitId ? item.IssuingFactor ?? 1m : 1m;

    protected static UserAccessRight Right(AccessArea area, bool view = true, bool edit = false) =>
        new() { Area = area, CanView = view, CanEdit = edit };

    /// <summary>
    /// The use cases run in process, as MMS Server runs them, as <paramref name="user"/> (none: no one is signed in), with
    /// the changes they publish recorded. <paramref name="replace"/> swaps what stands outside MMS, as TinapayanRMS does.
    /// </summary>
    protected ServiceProvider UseCasesAs(User? user, TimeProvider? clock = null, Action<IServiceCollection>? replace = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Default"] = fixture.ConnectionString })
            .Build();
        var services = new ServiceCollection();
        services.AddTinapayanMMSDatabase(configuration, clock);
        services.AddTinapayanMMSUseCases();
        if (clock is not null)
        {
            services.AddSingleton(clock);
        }

        services.AddSingleton<IServerBackups>(new NoBackups());
        services.AddSingleton(new AutomaticBackups(new NoBackups(), new JsonViewStateStore(Path.Combine(Path.GetTempPath(), $"tinapayanmms-{Guid.NewGuid():N}.json")), new NoBackups(), new AutomaticBackupWords("Settings → Backups")));
        services.AddSingleton(new BackupSchedule(IsDaily: true));
        services.AddSingleton<ICurrentUser>(new TestCurrentUser(user));
        services.AddSingleton<RecordedChanges>();
        services.AddSingleton<IChangeFeed>(provider => provider.GetRequiredService<RecordedChanges>());
        replace?.Invoke(services);
        return services.BuildServiceProvider();
    }

    /// <summary>A use case of <paramref name="provider"/>, in a scope of its own, as a request is.</summary>
    protected static T UseCase<T>(ServiceProvider provider)
        where T : notnull => provider.CreateScope().ServiceProvider.GetRequiredService<T>();

    private sealed class TestCurrentUser(User? user) : ICurrentUser
    {
        public User User => user ?? throw new NotSignedInException();

        public long SessionId => 0;
    }

    private sealed class NoBackups : IServerBackups, IDailyBackups, IBackupsLog
    {
        public string Folder => Path.GetTempPath();

        public Task<string> BackUpAsync(BackupKind kind, CancellationToken cancellationToken) => Task.FromResult(Path.Combine(Folder, kind + ".backup"));

        public IReadOnlyList<BackupFile> List() => [];

        public DatabaseBackup? NewestAutomatic() => null;

        public void EnsureCanCopyTo(string folder)
        {
        }

        public Task<DatabaseBackup?> NewestAsync(CancellationToken cancellationToken) => Task.FromResult<DatabaseBackup?>(null);

        public Task<DatabaseBackup?> NewestTakenAsync(CancellationToken cancellationToken) => Task.FromResult<DatabaseBackup?>(null);

        public Task<DatabaseBackup?> BackUpDailyIfDueAsync(DateTime now, CancellationToken cancellationToken) => Task.FromResult<DatabaseBackup?>(null);

        public Task AnalyzeAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task CopyToAsync(DatabaseBackup backup, string destinationPath, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<BackupProof> ProveAsync(DatabaseBackup backup, CancellationToken cancellationToken) => throw new NotSupportedException();

        public void Information(string message)
        {
        }

        public void Warning(string message, Exception? exception = null)
        {
        }
    }
}
