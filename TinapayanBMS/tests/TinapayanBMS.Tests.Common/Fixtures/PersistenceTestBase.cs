using Microsoft.EntityFrameworkCore;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;
using TinapayanBMS.Infrastructure;
using TinapayanBMS.Infrastructure.Repositories;

namespace TinapayanBMS.Tests.Common.Fixtures;

/// <summary>
/// The base of every test class on a database: the database is emptied before each test (Respawn), and contexts, a
/// factory and seeding helpers are made on it.
/// <para>
/// Each concrete class names its collection itself, as TinapayanRMS's do: [NotInParallel(DatabaseCollection.Name)] and
/// [ClassDataSource&lt;DatabaseFixture&gt;(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]. Without NotInParallel
/// the class's tests would run side by side against one database, each resetting it under the others; without the keyed
/// ClassDataSource, TUnit has no fixture to construct it with.
/// </para>
/// </summary>
public abstract class PersistenceTestBase(DatabaseFixtureBase fixture)
{
    protected static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    /// <summary>Empties the test database before each test.</summary>
    [Before(Test)]
    public Task ResetDatabaseAsync() => fixture.ResetAsync();

    protected TinapayanBMSDbContext CreateDbContext() => new(TinapayanBMSDbContext.CreateOptions(fixture.ConnectionString));

    /// <summary>A factory on the test database, as the app's host registers one on its own.</summary>
    protected IDbContextFactory<TinapayanBMSDbContext> CreateDbContextFactory() => new TestDbContextFactory(fixture.ConnectionString);

    /// <summary>
    /// Copies <paramref name="rms"/>'s recipes into the test database as the app's sync does (RmsSync), so a screen reads
    /// them from the copy, as it does in the app.
    /// </summary>
    protected async Task<RecipeSync> SyncAsync(FakeRmsRecipeSource rms, DateTime? at = null) =>
        await new RmsSync(rms, new RecipeCopyRepository(CreateDbContextFactory()), new TestClock(at ?? new DateTime(2026, 10, 31, 7, 0, 0)))
            .SyncAsync(Cancellation);

    /// <summary>A component group, saved straight to the database.</summary>
    protected async Task<ComponentGroup> AddGroupAsync(string name, int sortOrder, int? useByHours = null)
    {
        await using var dbContext = CreateDbContext();
        var group = new ComponentGroup { Name = name, SortOrder = sortOrder, UseByHours = useByHours };
        dbContext.ComponentGroups.Add(group);
        await dbContext.SaveChangesAsync(Cancellation);
        return group;
    }

    /// <summary>A member of staff holding <paramref name="roles"/>, saved straight to the database.</summary>
    protected async Task AddStaffAsync(string name, StaffRoles roles)
    {
        await using var dbContext = CreateDbContext();
        dbContext.Staff.Add(new StaffMember { Name = name, Roles = roles });
        await dbContext.SaveChangesAsync(Cancellation);
    }

    /// <summary>The order procedure's people: Ana Reyes plans, Ben Cruz supervises, Carla Diaz is QA.</summary>
    protected async Task AddBusinessStaffAsync()
    {
        await AddStaffAsync("Ana Reyes", StaffRoles.ProductionPlanner);
        await AddStaffAsync("Ben Cruz", StaffRoles.ProductionSupervisor);
        await AddStaffAsync("Carla Diaz", StaffRoles.QualityAssurance);
    }

    /// <summary>
    /// A Batch Sheet weighed and ready for its steps: an accepted order (R-1, 40 Pandesal for Saturday 5 Dec 2026), its
    /// schedule prepared by Ana Reyes and approved by Ben Cruz, one sheet issued, and its two kits, Dry (1,000 g of flour)
    /// and Wet (600 g of water), weighed against it. The business's staff, with Dana Go a Storekeeper and Eli Tan the Line Lead.
    /// </summary>
    protected async Task<(int SheetId, int OrderId)> WeighedSheetAsync()
    {
        await AddBusinessStaffAsync();
        await AddStaffAsync("Dana Go", StaffRoles.DryStorekeeper | StaffRoles.WetStorekeeper);
        await AddStaffAsync("Eli Tan", StaffRoles.LineLead);
        var store = await AddStoreAsync();
        var at = new DateTime(2026, 11, 30, 9, 0, 0);
        var order = new ProductionOrder
        {
            Kind = OrderKind.Replenishment, StoreId = store.Id, OrderNumber = "R-1", ReceivedAt = at, NeededOn = new DateOnly(2026, 12, 5),
            Status = OrderStatus.Accepted, AcceptedAt = at,
            Lines = [new ProductionOrderLine { SortOrder = 1, ProductId = 1, ProductName = "Pandesal", Quantity = 40m }],
        };
        await using (var dbContext = CreateDbContext())
        {
            dbContext.ProductionOrders.Add(order);
            await dbContext.SaveChangesAsync(Cancellation);
        }

        var plans = new SavedPlanRepository(CreateDbContextFactory());
        var plan = await plans.SaveAsync(
            new SavedPlan
            {
                Name = "Saturday", SavedAt = at, MakeOn = order.NeededOn, PreparedBy = "Ana Reyes",
                Lines = [new SavedPlanLine { ProductId = 1, ProductName = "Pandesal", Units = 40m }],
                Orders = [new SavedPlanOrder { ProductionOrderId = order.Id }],
            },
            Cancellation);
        var approved = await plans.ApproveAsync(plan.Id, plan.Version, "Ben Cruz", at, Cancellation);
        var sheet = (await plans.IssueSheetsAsync(
            approved.Id,
            approved.Version,
            [new BatchSheet { RmsSubAssemblyId = 10, MixName = "Pandesal Dough", BatchNumber = 1, BatchCount = 1, ForText = "Pandesal 40 pcs", OrdersServed = "R-1" }],
            at,
            Cancellation)).Single();

        await using (var dbContext = CreateDbContext())
        {
            Pack Kit(string group, string ingredient, decimal grams) => new()
            {
                BatchSheetId = sheet.Id, RmsSubAssemblyId = 10, MixName = "Pandesal Dough", RoleName = "Dough", BatchNumber = 1, GroupName = group,
                TotalGrams = grams, PreparedAt = at, Status = PackStatus.OnHand,
                Lines = [new PackLine { RmsIngredientId = 1, IngredientName = ingredient, Grams = grams }],
            };
            dbContext.PrepSessions.Add(new PrepSession
            {
                PreparedAt = at, Source = PrepSource.Schedule, SourceDescription = "PS-2026-0001 Batch Sheets",
                Packs = [Kit("Dry", "Flour", 1000m), Kit("Wet", "Water", 600m)],
            });
            await dbContext.SaveChangesAsync(Cancellation);
        }

        return (sheet.Id, order.Id);
    }

    /// <summary>
    /// The stock's place, materials and people, saved straight to the database (Respawn takes the seeded location away): the
    /// pre-weigh department at its seeded id; Flour (id 1) and Sugar (id 2), purchased, and Icing (id 3), made, in the recipe
    /// copy; Pia Santos the P&amp;W Officer, Dana Go the Dry Storekeeper, Fe Ramos the Wet Storekeeper and Carla Diaz QA.
    /// </summary>
    protected async Task AddStockSetupAsync()
    {
        await using var dbContext = CreateDbContext();
        dbContext.StockLocations.Add(new StockLocation { Id = StockLocation.PreWeighId, Name = "Pre-weigh" });
        dbContext.RecipeIngredients.AddRange(
            new RecipeIngredient { Id = 1, Name = "Flour", CategoryId = 1, CategoryName = "Dry Goods", Source = "Purchased" },
            new RecipeIngredient { Id = 2, Name = "Sugar", CategoryId = 1, CategoryName = "Dry Goods", Source = "Purchased" },
            new RecipeIngredient { Id = 3, Name = "Icing", CategoryId = 2, CategoryName = "Made", Source = "Made" });
        dbContext.RecipeMaterials.Add(new RecipeMaterial { Id = 1, Name = "Flour", Type = "Ingredient", Unit = "g", BuyUnit = "bag", BaseUnitsPerBuyUnit = 25000m, BuyUnitPrice = 1250m });
        dbContext.Staff.AddRange(
            new StaffMember { Name = "Pia Santos", Roles = StaffRoles.PurchasingAndWarehouseOfficer },
            new StaffMember { Name = "Dana Go", Roles = StaffRoles.DryStorekeeper },
            new StaffMember { Name = "Fe Ramos", Roles = StaffRoles.WetStorekeeper },
            new StaffMember { Name = "Carla Diaz", Roles = StaffRoles.QualityAssurance });
        await dbContext.SaveChangesAsync(Cancellation);
    }

    /// <summary>A lot on pre-weigh's card of flour (id 1), or of another of <see cref="AddStockSetupAsync"/>'s, as a transfer from the warehouse left it.</summary>
    protected async Task AddLotAsync(string lot, decimal grams, DateOnly expiry, int materialId = 1, string material = "Flour")
    {
        await using var dbContext = CreateDbContext();
        dbContext.StockMovements.Add(new StockMovement
        {
            At = new DateTime(2026, 12, 1, 7, 0, 0), LocationId = StockLocation.PreWeighId, RmsMaterialId = materialId, MaterialName = material, Lot = lot, Expiry = expiry,
            Kind = StockMovementKind.TransferIn, Quantity = grams, Reference = "MRS-2026-0900", By = "Dana Go",
        });
        await dbContext.SaveChangesAsync(Cancellation);
    }

    /// <summary>
    /// What a requisition is issued from: <see cref="AddStockSetupAsync"/>'s place and people with Ana Reyes to plan; PS-2026-0001
    /// for Saturday 5 Dec 2026 (approved, or not) with its Batch Sheet BS-2026-0001 and its requirement of 60 kg of flour; and
    /// 12 kg of flour in pre-weigh (P-1). Returns the schedule's id.
    /// </summary>
    protected async Task<int> AddScheduleToIssueAsync(bool approved = true)
    {
        var (at, saturday) = (new DateTime(2026, 12, 1, 8, 0, 0), new DateOnly(2026, 12, 5));
        await AddStockSetupAsync();
        await AddStaffAsync("Ana Reyes", StaffRoles.ProductionPlanner);
        await AddLotAsync("P-1", 12000m, new DateOnly(2027, 1, 1));
        await using var dbContext = CreateDbContext();
        var plan = new SavedPlan
        {
            Name = "Saturday", SavedAt = at, MakeOn = saturday, ScheduleNumber = "PS-2026-0001", Revision = 1, PreparedBy = "Ana Reyes",
            ApprovedBy = approved ? "Ben Cruz" : null, ApprovedAt = approved ? at : null,
        };
        dbContext.SavedPlans.Add(plan);
        await dbContext.SaveChangesAsync(Cancellation);
        dbContext.BatchSheets.Add(new BatchSheet { Number = "BS-2026-0001", SavedPlanId = plan.Id, ScheduleRevision = 1, MixName = "Pandesal Dough", BatchNumber = 1, BatchCount = 1, IssuedAt = at });
        AddRequirement(dbContext, plan);
        await dbContext.SaveChangesAsync(Cancellation);
        return plan.Id;
    }

    /// <summary>The schedule revised and approved again, with its next revision's requirement, of 60 kg of flour as before.</summary>
    protected async Task ReviseScheduleAsync(int planId)
    {
        await using var dbContext = CreateDbContext();
        var plan = await dbContext.SavedPlans.SingleAsync(p => p.Id == planId, Cancellation);
        plan.Revision++;
        AddRequirement(dbContext, plan);
        await dbContext.SaveChangesAsync(Cancellation);
    }

    private static void AddRequirement(TinapayanBMSDbContext dbContext, SavedPlan plan) => dbContext.MaterialRequirements.Add(new MaterialRequirement
    {
        Number = $"MRQ-2026-000{plan.Revision}", SavedPlanId = plan.Id, ScheduleNumber = plan.ScheduleNumber!, ScheduleRevision = plan.Revision, ProductionDay = plan.MakeOn!.Value,
        ComputedBy = "Ana Reyes", ComputedAt = plan.SavedAt,
        Lines = [new MaterialRequirementLine { RmsMaterialId = 1, MaterialName = "Flour", Kits = "Dry", RequiredGrams = 60000m }],
    });

    /// <summary>A store, saved straight to the database (Respawn takes the seeded Main Store away with the rest).</summary>
    protected async Task<Store> AddStoreAsync(string name = "Main Store", bool isActive = true)
    {
        await using var dbContext = CreateDbContext();
        var store = new Store { Name = name, IsActive = isActive };
        dbContext.Stores.Add(store);
        await dbContext.SaveChangesAsync(Cancellation);
        return store;
    }

    /// <summary>
    /// A product in the recipe copy, saved straight to the database, for a test that needs only the product list (the
    /// order checks), not its recipe: <see cref="SyncAsync"/> copies a whole recipe.
    /// </summary>
    protected async Task AddRecipeProductAsync(int id, string name, string stage = RmsStages.Production)
    {
        await using var dbContext = CreateDbContext();
        dbContext.RecipeProducts.Add(new RecipeProduct { Id = id, Name = name, Stage = stage });
        await dbContext.SaveChangesAsync(Cancellation);
    }
}
