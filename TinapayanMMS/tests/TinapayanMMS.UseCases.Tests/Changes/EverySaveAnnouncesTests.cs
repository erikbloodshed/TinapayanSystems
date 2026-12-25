using System.Reflection;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Changes;
using TinapayanMMS.UseCases.Data;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.MaterialTransfers;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.StockControl;
using TinapayanMMS.UseCases.StockReturns;
using TinapayanMMS.UseCases.Suppliers;
using TinapayanMMS.UseCases.Tests.Fixtures;

namespace TinapayanMMS.UseCases.Tests.Changes;

/// <summary>
/// Every save tells the other PCs what it changed (docs/adr/0005), or their screens go on showing what was. Each save there is
/// runs once, in the order a shop would do them, and what the database holds is compared before and after it: each kind
/// of record that isn't what it was has to have been announced. A new save fails here until it's added.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class EverySaveAnnouncesTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.Now);

    /// <summary>
    /// What a change to each table is announced as; null for what no screen shows. A sublocation is remembered by the posting that
    /// names it first, and told of as its stock is: Settings → Locations reloads on either.
    /// </summary>
    private static readonly Dictionary<string, ChangeArea?> AreaOf = new()
    {
        ["app_keys"] = ChangeArea.ServerSettings, ["security_settings"] = ChangeArea.ServerSettings, ["user_sessions"] = ChangeArea.ServerSettings,
        ["users"] = ChangeArea.Users, ["user_access_rights"] = ChangeArea.Users,
        ["units_of_measure"] = ChangeArea.UnitsOfMeasure, ["item_categories"] = ChangeArea.Categories, ["departments"] = ChangeArea.Departments,
        ["locations"] = ChangeArea.Locations, ["sublocations"] = ChangeArea.Locations, ["taxing_schemes"] = ChangeArea.TaxingSchemes,
        ["stores_settings"] = ChangeArea.StoresSettings, ["print_settings"] = ChangeArea.PrintSettings,
        ["suppliers"] = ChangeArea.Suppliers,
        ["items"] = ChangeArea.Items, ["supplier_items"] = ChangeArea.Items, ["item_unit_changes"] = ChangeArea.Items,
        ["purchase_orders"] = ChangeArea.PurchaseOrders, ["purchase_order_lines"] = ChangeArea.PurchaseOrders, ["received_lines"] = ChangeArea.PurchaseOrders,
        ["material_transfers"] = ChangeArea.MaterialTransfers, ["issued_lines"] = ChangeArea.MaterialTransfers,
        ["stock_returns"] = ChangeArea.Returns, ["stock_return_lines"] = ChangeArea.Returns,
        ["stock_adjustments"] = ChangeArea.StockControl, ["stock_adjustment_lines"] = ChangeArea.StockControl,
        ["stock_transfers"] = ChangeArea.StockControl, ["stock_transfer_lines"] = ChangeArea.StockControl,
        ["count_sheets"] = ChangeArea.StockControl, ["count_sheet_lines"] = ChangeArea.StockControl,
        ["stock_levels"] = ChangeArea.Stock, ["stock_movements"] = ChangeArea.Stock,
        ["form_series"] = null, ["save_keys"] = null,
    };

    /// <summary>The saves that tell no one, and why.</summary>
    private static readonly Dictionary<(Type, string), string> TellsNoOne = new()
    {
        [(typeof(ISignIn), nameof(ISignIn.CreateFirstAdministratorAsync))] = "no one else can be signed in yet",
        [(typeof(ISignIn), nameof(ISignIn.SignInAsync))] = "every sign-in would load Settings' screens on every PC: Sign-Ins shows it when it's next opened",
        [(typeof(IMyAccount), nameof(IMyAccount.SignOutAsync))] = "as signing in",
        [(typeof(IMyAccount), nameof(IMyAccount.SetDefaultLocationAsync))] = "only its user's own My Account shows it",
    };

    private readonly HashSet<(Type, string)> _done = [];
    private readonly List<string> _unsaid = [];
    private readonly List<ServiceProvider> _services = [];

    [Test]
    public async Task Every_save_tells_of_each_kind_of_record_it_changed()
    {
        var admin = await SeedUserAsync("admin", isAdministrator: true);
        using var services = UseCasesAs(admin);
        _services.Add(services);

        await SettingsAsync();
        var (kg, gram) = (await IdOfUnitAsync("kg"), await IdOfUnitAsync("g"));
        var production = (await Of<IDepartmentEditor>().GetAllAsync(Cancellation)).Single().Id;
        var chiller = (await Of<ILocationEditor>().GetAllAsync(Cancellation)).Single(l => l.Name == "Chiller").Id;

        var mills = await SavesAsync<ISupplierEditor, int>(nameof(ISupplierEditor.SaveAsync), e => e.SaveAsync(
            new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation));
        var flour = await ItemsAsync(kg, chiller, mills);
        var order = await PurchasingAsync(flour, kg, mills);
        await TransfersAndReturnsAsync(flour, kg, production, mills, order);
        await StockControlAsync(flour, chiller);

        var item = await Of<IItemQueries>().GetAsync(flour, Cancellation);
        await SavesAsync<IItemEditor, int>(nameof(IItemEditor.SaveAsync), e => e.SaveAsync(
            new ItemSaveRequest(item with { StandardUnitId = gram }, item.UpdatedAt, new UnitConversionAnswer(kg, 1000m)), Cancellation));
        await ImportsAsync();
        await AccountsAsync(admin);
        await SavesAsync<IMasterReset, string>(nameof(IMasterReset.ResetAsync), e => e.ResetAsync(new MasterResetRequest(TestPassword, "RESET"), Cancellation));

        string.Join("; ", _unsaid).Should().BeEmpty("another PC's screen would go on showing what was");
        Saves().Except(_done).Except(TellsNoOne.Keys).Select(save => $"{save.Item1.Name}.{save.Item2}").Should().BeEmpty(
            "every save runs here, or says in TellsNoOne why no one is told");
        TellsNoOne.Keys.Except(Saves()).Should().BeEmpty("what's gone needs no reason");
    }

    private async Task SettingsAsync()
    {
        await SavesAsync<IUnitOfMeasureEditor>(nameof(IUnitOfMeasureEditor.SaveAsync), e => e.SaveAsync(
            new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "gram", "g")], [], []), Cancellation));
        await SavesAsync<ICategoryEditor>(nameof(ICategoryEditor.SaveAsync), e => e.SaveAsync(new([new CategoryDetail(0, "Dry")], [], []), Cancellation));
        await SavesAsync<ILocationEditor>(nameof(ILocationEditor.SaveAsync), e => e.SaveAsync(new([new LocationDetail(0, "Chiller", true, ["C1"])], [], []), Cancellation));
        await SavesAsync<IDepartmentEditor>(nameof(IDepartmentEditor.SaveAsync), e => e.SaveAsync(new([new DepartmentDetail(0, "Production", true)], [], []), Cancellation));
        var scheme = (await Of<ITaxingSchemeEditor>().GetAllAsync(Cancellation))[0];
        await SavesAsync<ITaxingSchemeEditor>(nameof(ITaxingSchemeEditor.SaveAsync), e => e.SaveAsync(new([], [scheme with { Name = "Renamed" }], []), Cancellation));
        await SavesAsync<IStoresSettingsEditor>(nameof(IStoresSettingsEditor.SaveAsync), e => e.SaveAsync(
            new StoresSettingsDetail(new ReceivingFields(Sublocation: true), AllowsNegativeStock: false), Cancellation));
        var print = await Of<IPrintSettingsEditor>().GetAsync(Cancellation);
        await SavesAsync<IPrintSettingsEditor>(nameof(IPrintSettingsEditor.SaveAsync), e => e.SaveAsync(print with { ShopName = "The shop" }, Cancellation));
    }

    private async Task<int> ItemsAsync(int kg, int chiller, int mills)
    {
        var flour = await SavesAsync<IItemEditor, int>(nameof(IItemEditor.SaveAsync), e => e.SaveAsync(new ItemSaveRequest(new(
            0, "Flour", null, null, kg, null, null, null, null, null, null, mills, null, Location.WarehouseId, "A1", null, true, null, null, []), null), Cancellation));
        await SavesAsync<IItemEditor>(nameof(IItemEditor.RenameAsync), e => e.RenameAsync(new ItemRename(flour, "Bread Flour", []), Cancellation));
        var dry = (await Of<ICategoryEditor>().GetAllAsync(Cancellation)).Single().Id;
        await SavesAsync<IItemEditor>(nameof(IItemEditor.MoveAsync), e => e.MoveAsync(new ItemMoves([new ItemMove(flour, dry)], []), Cancellation));
        var item = await Of<IItemQueries>().GetAsync(flour, Cancellation);
        await SavesAsync<IItemEditor, int>(nameof(IItemEditor.SaveAsync), e => e.SaveAsync(
            new ItemSaveRequest(item, item.UpdatedAt, Storage: [new StorageChange(chiller, "C1", 0m, 6m)]), Cancellation));
        return flour;
    }

    // An order goods came on; its id.
    private async Task<int> PurchasingAsync(int flour, int kg, int mills)
    {
        PurchaseOrderSaveRequest New() => new(new PurchaseOrderDetail(
            0, null, PurchaseOrderStatus.Placed, Today, mills, null, null, null, 0, null, null, [new PurchaseOrderLineDetail(0, flour, kg, 100m, 50m)]), null);
        async Task<PurchaseOrderStep> StepAsync(int id, string? why = null) => new(id, (await Of<IPurchaseOrderQueries>().GetAsync(id, Cancellation)).UpdatedAt, why);

        var order = await SavesAsync<IPurchaseOrderEditor, int>(nameof(IPurchaseOrderEditor.SaveAsync), e => e.SaveAsync(New(), Cancellation));
        var placed = await Of<IPurchaseOrderQueries>().GetAsync(order, Cancellation);
        await SavesAsync<IPurchaseOrderStockEditor>(nameof(IPurchaseOrderStockEditor.SaveAsync), e => e.SaveAsync(
            new PurchaseOrderStockRequest(
                order, [Came(flour, kg, 60m, Location.WarehouseId, "A1") with { PurchaseOrderLineId = placed.Lines.Single().Id, ReceivedOn = Today }], placed.UpdatedAt), Cancellation));

        // What came is priced again with its order.
        var priced = await Of<IPurchaseOrderQueries>().GetAsync(order, Cancellation);
        await SavesAsync<IPurchaseOrderEditor, int>(nameof(IPurchaseOrderEditor.SaveAsync), e => e.SaveAsync(
            new PurchaseOrderSaveRequest(priced with { Lines = [priced.Lines.Single() with { UnitPrice = 55m }] }, priced.UpdatedAt), Cancellation));
        var complete = await StepAsync(order, "Out of stock");
        await SavesAsync<IPurchaseOrderEditor>(nameof(IPurchaseOrderEditor.CompleteAsync), e => e.CompleteAsync(complete, Cancellation));
        var reopen = await StepAsync(order);
        await SavesAsync<IPurchaseOrderEditor>(nameof(IPurchaseOrderEditor.ReopenAsync), e => e.ReopenAsync(reopen, Cancellation));

        var made = await SavesAsync<IPurchaseOrderEditor, IReadOnlyList<int>>(nameof(IPurchaseOrderEditor.MakeOrdersAsync), e => e.MakeOrdersAsync(
            new MakeOrdersRequest([new MakeOrderLine(flour, mills, kg, 5m, 50m)]), Cancellation));
        var cancel = await StepAsync(made.Single(), "Not needed");
        await SavesAsync<IPurchaseOrderEditor>(nameof(IPurchaseOrderEditor.CancelAsync), e => e.CancelAsync(cancel, Cancellation));
        var delete = await StepAsync(made.Single());
        await SavesAsync<IPurchaseOrderEditor>(nameof(IPurchaseOrderEditor.DeleteAsync), e => e.DeleteAsync(delete, Cancellation));
        return order;
    }

    private async Task TransfersAndReturnsAsync(int flour, int kg, int production, int mills, int order)
    {
        MaterialTransferSaveRequest New() => new(new MaterialTransferDetail(
            0, string.Empty, MaterialTransferStatus.Draft, Today, production, Location.WarehouseId, null, null, null, 0, null, null,
            [new IssuedLineDetail(0, flour, kg, 10m, Location.WarehouseId, "A1", Today)]), null);
        async Task<MaterialTransferStep> TransferStepAsync(int id) => new(id, (await Of<IMaterialTransferQueries>().GetAsync(id, Cancellation)).UpdatedAt);

        var draft = await SavesAsync<IMaterialTransferEditor, int>(nameof(IMaterialTransferEditor.SaveAsync), e => e.SaveAsync(New(), Cancellation));
        var unwanted = await TransferStepAsync(draft);
        await SavesAsync<IMaterialTransferEditor>(nameof(IMaterialTransferEditor.DeleteAsync), e => e.DeleteAsync(unwanted, Cancellation));
        var transfer = await SavesAsync<IMaterialTransferEditor, int>(nameof(IMaterialTransferEditor.TransferAsync), e => e.TransferAsync(New(), Cancellation));
        var reopen = await TransferStepAsync(transfer);
        await SavesAsync<IMaterialTransferEditor>(nameof(IMaterialTransferEditor.ReopenAsync), e => e.ReopenAsync(reopen, Cancellation));

        var came = (await Of<IStockReturnQueries>().SourcesAsync(ReturnDirection.ToSupplier, mills, Cancellation)).Single(s => s.FormId == order);
        StockReturnSaveRequest Back() => new(new StockReturnDetail(
            0, string.Empty, ReturnDirection.ToSupplier, ReturnStatus.Draft, Today, mills, null, null, null, 0, null, null,
            [new StockReturnLineDetail(0, came.SourceLineId, null, 5m, Location.WarehouseId, "A1", Today, "Wet")]), null);
        async Task<StockReturnStep> ReturnStepAsync(int id) => new(id, (await Of<IStockReturnQueries>().GetAsync(id, Cancellation)).UpdatedAt);

        var draftReturn = await SavesAsync<IStockReturnEditor, int>(nameof(IStockReturnEditor.SaveAsync), e => e.SaveAsync(Back(), Cancellation));
        var unwantedReturn = await ReturnStepAsync(draftReturn);
        await SavesAsync<IStockReturnEditor>(nameof(IStockReturnEditor.DeleteAsync), e => e.DeleteAsync(unwantedReturn, Cancellation));
        var returned = await SavesAsync<IStockReturnEditor, int>(nameof(IStockReturnEditor.ReturnAsync), e => e.ReturnAsync(Back(), Cancellation));
        var reopenReturn = await ReturnStepAsync(returned);
        await SavesAsync<IStockReturnEditor>(nameof(IStockReturnEditor.ReopenAsync), e => e.ReopenAsync(reopenReturn, Cancellation));
    }

    private async Task StockControlAsync(int flour, int chiller)
    {
        var wastage = new StockAdjustmentSaveRequest(new StockAdjustmentDetail(
            0, AdjustmentKind.Wastage, null, AdjustmentStatus.Draft, Today, null, null, 0, null, null, null, null,
            [new StockAdjustmentLineDetail(flour, Location.WarehouseId, "A1", 0m, -2m, WastageReason.Damaged)]), null);
        var draft = await SavesAsync<IStockAdjustmentEditor, int>(nameof(IStockAdjustmentEditor.SaveAsync), e => e.SaveAsync(wastage, Cancellation));
        await SavesAsync<IStockAdjustmentEditor>(nameof(IStockAdjustmentEditor.DeleteAsync), e => e.DeleteAsync(draft, Cancellation));
        await SavesAsync<IStockAdjustmentEditor, int>(nameof(IStockAdjustmentEditor.PostAsync), e => e.PostAsync(wastage, Cancellation));

        var moved = new StockTransferSaveRequest(new StockTransferDetail(
            0, null, ReceiptStatus.Draft, Today, null, null, null, null, [new StockTransferLineDetail(flour, Location.WarehouseId, "A1", chiller, "C1", 3m)]), null);
        var draftMove = await SavesAsync<IStockTransferEditor, int>(nameof(IStockTransferEditor.SaveAsync), e => e.SaveAsync(moved, Cancellation));
        await SavesAsync<IStockTransferEditor>(nameof(IStockTransferEditor.DeleteAsync), e => e.DeleteAsync(draftMove, Cancellation));
        await SavesAsync<IStockTransferEditor, int>(nameof(IStockTransferEditor.PostAsync), e => e.PostAsync(moved, Cancellation));

        var count = new CountSheetSaveRequest(new CountSheetDetail(
            0, null, CountSheetStatus.Open, Today, null, null, null, null, null, null, [new CountSheetLineDetail(flour, Location.WarehouseId, "A1", null, null)]), null);
        var unwanted = await SavesAsync<ICountSheetEditor, int>(nameof(ICountSheetEditor.SaveAsync), e => e.SaveAsync(count, Cancellation));
        var cancel = new CountSheetStep(unwanted, (await Of<ICountSheetQueries>().GetAsync(unwanted, Cancellation)).UpdatedAt);
        await SavesAsync<ICountSheetEditor>(nameof(ICountSheetEditor.CancelAsync), e => e.CancelAsync(cancel, Cancellation));
        var id = await SavesAsync<ICountSheetEditor, int>(nameof(ICountSheetEditor.StartAsync), e => e.StartAsync(count, Cancellation));
        var started = await Of<ICountSheetQueries>().GetAsync(id, Cancellation);
        await SavesAsync<ICountSheetEditor, int>(nameof(ICountSheetEditor.CompleteAsync), e => e.CompleteAsync(
            new CountSheetSaveRequest(started with { Lines = [started.Lines.Single() with { Counted = 1m }] }, started.UpdatedAt), Cancellation));
    }

    private async Task ImportsAsync()
    {
        foreach (var (kind, csv) in new[]
        {
            (DataKind.Items, "Name,Standard Unit\r\nSalt,kg\r\n"),
            (DataKind.Suppliers, "Name\r\nSea Co\r\n"),
            (DataKind.Catalog, "Supplier,Item,Last Price\r\nSea Co,Salt,20\r\n"),
            (DataKind.Stock, "Item,Location,Sublocation,Quantity,Unit\r\nSalt,Warehouse,B2,5,kg\r\n"),
        })
        {
            var result = await SavesAsync<IDataTransfer, ImportResult>(nameof(IDataTransfer.ImportAsync), e => e.ImportAsync(new(kind, csv), Cancellation));
            result.Problems.Should().BeEmpty(kind.ToString());
        }
    }

    private async Task AccountsAsync(User admin)
    {
        await SavesAsync<IUserEditor, int>(nameof(IUserEditor.SaveAsync), e => e.SaveAsync(
            new UserSaveRequest(0, "ben", "Ben", false, true, [new AreaRight(AccessArea.Items, true, false)], TestPassword, null), Cancellation));
        await SavesAsync<IMyAccount>(nameof(IMyAccount.ChangePasswordAsync), e => e.ChangePasswordAsync(new PasswordChange(TestPassword, TestPassword + "!"), Cancellation));
        await SavesAsync<IMyAccount>(nameof(IMyAccount.ChangePasswordAsync), e => e.ChangePasswordAsync(new PasswordChange(TestPassword + "!", TestPassword), Cancellation));

        await SavesAsync<IAppKeys, string>(nameof(IAppKeys.CreateAsync), e => e.CreateAsync(new AppKeyRequest("TinapayanRMS", null, null, AppKeyUse.Prices), Cancellation));
        var key = (await Of<IAppKeys>().ListAsync(Cancellation)).Single().Id;
        await SavesAsync<IAppKeys>(nameof(IAppKeys.RemoveAsync), e => e.RemoveAsync(key, Cancellation));

        await Of<ISignIn>().SignInAsync(new SignInRequest(admin.UserName, TestPassword, "OFFICE"), Cancellation);
        var session = (await Of<IServerSettings>().ListSessionsAsync(Cancellation)).Single().Id;
        await SavesAsync<IServerSettings>(nameof(IServerSettings.EndSessionAsync), e => e.EndSessionAsync(session, Cancellation));
        await SavesAsync<IServerSettings>(nameof(IServerSettings.SaveSecurityAsync), e => e.SaveSecurityAsync(new SecuritySettingsDetail(8, 5), Cancellation));

        // Files, not records.
        await SavesAsync<IServerSettings, string>(nameof(IServerSettings.BackUpNowAsync), e => e.BackUpNowAsync(Cancellation), ChangeArea.ServerSettings);
        await SavesAsync<IServerSettings, BackupStatus>(
            nameof(IServerSettings.SetBackupCopyFolderAsync), e => e.SetBackupCopyFolderAsync(null, Cancellation), ChangeArea.ServerSettings);
    }

    private ServiceProvider Services => _services.Single();

    private T Of<T>()
        where T : notnull => UseCase<T>(Services);

    private async Task<int> IdOfUnitAsync(string abbreviation) =>
        (await Of<IUnitOfMeasureEditor>().GetAllAsync(Cancellation)).Single(u => u.Abbreviation == abbreviation).Id;

    private Task<bool> SavesAsync<T>(string name, Func<T, Task> save, params ChangeArea[] besides)
        where T : notnull => SavesAsync<T, bool>(name, async useCase =>
        {
            await save(useCase);
            return true;
        }, besides);

    // Runs a save, and notes each kind of record it changed that it didn't tell of, and each item whose stock did.
    private async Task<TAnswer> SavesAsync<T, TAnswer>(string name, Func<T, Task<TAnswer>> save, params ChangeArea[] besides)
        where T : notnull
    {
        _done.Add((typeof(T), name));
        var changes = Services.GetRequiredService<RecordedChanges>();
        var said = changes.Published.Count;
        var (tables, stock) = (await TablesAsync(), await StockAsync());

        var answer = await save(Of<T>());

        var published = changes.Published.Skip(said).ToList();
        var after = await TablesAsync();
        var changed = after.Where(t => tables[t.Key] != t.Value).Select(t => t.Key).ToList();
        (changed.Count + besides.Length).Should().BePositive($"{typeof(T).Name}.{name} has to change something for this to check it");
        foreach (var table in changed)
        {
            AreaOf.Should().ContainKey(table, "a new table says here what a change to it is announced as");
        }

        _unsaid.AddRange(changed.Where(t => t != "sublocations" || !published.Exists(p => p.Area == ChangeArea.Stock))
            .Select(t => AreaOf[t]).OfType<ChangeArea>().Concat(besides).Distinct()
            .Except(published.Select(p => p.Area)).Select(area => $"{typeof(T).Name}.{name}: {area}"));

        // A Master Reset leaves none to tell of one by one.
        var stockAfter = await StockAsync();
        _unsaid.AddRange(stock.Keys.Union(stockAfter.Keys)
            .Where(item => stockAfter.Count > 0 && stock.GetValueOrDefault(item) != stockAfter.GetValueOrDefault(item) && !published.Contains((ChangeArea.Items, item)))
            .Select(item => $"{typeof(T).Name}.{name}: the stock of item {item}"));
        return answer;
    }

    // What each table holds, as one figure: the same only when every row is.
    private async Task<Dictionary<string, string>> TablesAsync()
    {
        await using var db = CreateDbContext();
        var tables = db.Model.GetEntityTypes().Select(t => t.GetSchemaQualifiedTableName()).OfType<string>().Distinct();
        var sql = string.Join(" UNION ALL ", tables.Select(t =>
            $"SELECT '{t.Split('.')[^1]}|' || md5(coalesce(string_agg(r::text, '|' ORDER BY r::text), '')) AS \"Value\" FROM {t} r"));
        return (await db.Database.SqlQueryRaw<string>(sql).ToListAsync(Cancellation)).Select(r => r.Split('|')).ToDictionary(r => r[0], r => r[1]);
    }

    // Each item's stock at each place: a move between places changes what its screen shows, but not its total.
    private async Task<Dictionary<long, string>> StockAsync()
    {
        await using var db = CreateDbContext();
        var levels = await db.StockLevels.AsNoTracking().OrderBy(l => l.LocationId).ThenBy(l => l.Sublocation).ToListAsync(Cancellation);
        return levels.GroupBy(l => (long)l.ItemId)
            .ToDictionary(g => g.Key, g => string.Join("; ", g.Select(l => FormattableString.Invariant($"{l.LocationId}/{l.Sublocation}: {l.Quantity}"))));
    }

    /// <summary>Every save there is: each use case's methods, inherited ones too, but the reads.</summary>
    private static IEnumerable<(Type, string)> Saves() =>
        from useCase in typeof(UseCaseRegistration).Assembly.GetExportedTypes()
        where useCase.IsInterface && !useCase.IsGenericTypeDefinition && !useCase.Name.EndsWith("Queries", StringComparison.Ordinal)
        from method in useCase.GetInterfaces().Append(useCase).SelectMany(i => i.GetMethods(BindingFlags.Public | BindingFlags.Instance))
        where typeof(Task).IsAssignableFrom(method.ReturnType) && !Reads.Any(read => method.Name.StartsWith(read, StringComparison.Ordinal))
        select (useCase, method.Name);

    private static readonly string[] Reads = ["Get", "List", "Export"];
}
