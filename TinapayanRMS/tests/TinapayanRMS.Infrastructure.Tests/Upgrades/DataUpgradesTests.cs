using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Infrastructure.Tests.Fixtures;
using TinapayanRMS.Infrastructure.Upgrades;
using TinapayanRMS.Tests.Common.Fixtures;

namespace TinapayanRMS.Infrastructure.Tests.Upgrades;

/// <summary>
/// The one-time changes to the data a schema change needs (DataUpgrades): made once on a database as it's migrated, in
/// order, and recorded so they're never made again.
/// </summary>
[NotInParallel(DatabaseCollection.B)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.B)]
public class DataUpgradesTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public async Task Migrating_a_database_makes_the_upgrades_it_hasnt_had_and_records_them()
    {
        await using var dbContext = CreateDbContext();

        await dbContext.Database.MigrateAsync(Cancellation);

        (await dbContext.DataUpgrades.Select(u => u.Id).ToListAsync(Cancellation)).Should().Contain(
            ["2026-11-05 section names", "2026-11-05 target buffers", "2026-11-09 innovation stage", "2026-11-12 product folders", "2026-11-26 roles into other sections", "2026-12-03 brand price packs", "2026-12-03 suppliers", "2026-12-04 packaging line units"]);
    }

    [Test]
    public async Task The_roles_into_other_sections_upgrade_ticks_the_roles_already_on_anothers_lines_once()
    {
        var doughRoleId = await AddRoleAsync("Dough", sortOrder: 1, isProductOwned: true);
        var spongeRoleId = await AddRoleAsync("Sponge", sortOrder: 2, isProductOwned: true, canGoIntoOtherSections: true);
        var fillingRoleId = await AddRoleAsync("Filling", sortOrder: 3, isProductOwned: true);
        var flourId = await AddIngredientAsync("Flour", costPerGram: 0.05m);
        var productId = await AddProductAsync("Spanish Bread");
        await SaveRecipeAsync(productId, new RecipeDraft(
            [
                new NewSubAssemblyDraft(doughRoleId, [(flourId, 1000m)], UsageAuthoredField.WeightPerPiece, 60m)
                {
                    SectionLines = [new SectionLineDraft(RecipeDraft.SectionIdOf(0, 1), 300m, null, 1)],
                },
                new NewSubAssemblyDraft(spongeRoleId, [(flourId, 400m)], UsageAuthoredField.WeightPerPiece, 0m),
                new NewSubAssemblyDraft(fillingRoleId, [(flourId, 100m)], UsageAuthoredField.WeightPerPiece, 10m),
            ],
            []));
        await using (var dbContext = CreateDbContext())
        {
            // As the column came in: unticked everywhere.
            await dbContext.SubAssemblyRoles.ExecuteUpdateAsync(set => set.SetProperty(r => r.CanGoIntoOtherSections, false), Cancellation);
            await DataUpgrades.RunAsync(dbContext, Cancellation);
        }

        (await TickedRolesAsync()).Should().Equal("Sponge");

        // Made once: a role ticked or unticked since stays as it is.
        await using (var dbContext = CreateDbContext())
        {
            await dbContext.SubAssemblyRoles.Where(r => r.Id == fillingRoleId).ExecuteUpdateAsync(set => set.SetProperty(r => r.CanGoIntoOtherSections, true), Cancellation);
            await dbContext.SubAssemblyRoles.Where(r => r.Id == spongeRoleId).ExecuteUpdateAsync(set => set.SetProperty(r => r.CanGoIntoOtherSections, false), Cancellation);
            await DataUpgrades.RunAsync(dbContext, Cancellation);
        }

        (await TickedRolesAsync()).Should().Equal("Filling");
    }

    private async Task<List<string>> TickedRolesAsync()
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.SubAssemblyRoles.Where(r => r.CanGoIntoOtherSections).OrderBy(r => r.Name).Select(r => r.Name).ToListAsync(Cancellation);
    }

    [Test]
    public async Task The_section_names_upgrade_reads_each_products_own_label_from_its_name_once()
    {
        var fillingRoleId = await AddRoleAsync("Filling", isProductOwned: true);
        var productId = await AddProductAsync("Ensaymada");
        int namedId, plainId, numberedId, keptId, standaloneId;
        await using (var dbContext = CreateDbContext())
        {
            SubAssembly Add(string name, int? ownerId)
            {
                var subAssembly = new SubAssembly { Name = name, RoleId = fillingRoleId, OwnerProductId = ownerId };
                dbContext.SubAssemblies.Add(subAssembly);
                return subAssembly;
            }

            // As they were saved before section names were stored: the label only in the name.
            var named = Add("Ensaymada Filling: Ube", productId);
            var plain = Add("Ensaymada Filling", productId);
            var numbered = Add("Ensaymada Filling 2", productId);
            var kept = Add("Pan de Coco", productId);
            var standalone = Add("Ensaymada Filling: Cheese", null);
            await dbContext.SaveChangesAsync(Cancellation);
            (namedId, plainId, numberedId, keptId, standaloneId) = (named.Id, plain.Id, numbered.Id, kept.Id, standalone.Id);
        }

        await using (var dbContext = CreateDbContext())
        {
            await DataUpgrades.RunAsync(dbContext, Cancellation);
        }

        (await SectionNameOfAsync(namedId)).Should().Be("Ube");
        (await SectionNameOfAsync(plainId)).Should().BeNull();
        (await SectionNameOfAsync(numberedId)).Should().BeNull("the number only kept its name apart");
        (await SectionNameOfAsync(keptId)).Should().Be("Pan de Coco", "it went by all of its name, which it keeps");
        (await SectionNameOfAsync(standaloneId)).Should().BeNull("one on the Sub-Assemblies screen goes by its name");

        // Made once: a section name changed since stays as it is.
        await using (var dbContext = CreateDbContext())
        {
            await dbContext.SubAssemblies.Where(s => s.Id == namedId).ExecuteUpdateAsync(set => set.SetProperty(s => s.SectionName, "Purple Yam"), Cancellation);
            await DataUpgrades.RunAsync(dbContext, Cancellation);
        }

        (await SectionNameOfAsync(namedId)).Should().Be("Purple Yam");
    }

    [Test]
    public async Task The_target_buffers_upgrade_gives_each_purchased_material_without_one_its_buffer_once()
    {
        var flourId = await AddIngredientAsync("Flour", costPerGram: 0.05m, bufferedCostPerGram: 0.055m);
        var sugarId = await AddIngredientAsync("Sugar", costPerGram: 0.09m);
        var syrupId = await AddMadeIngredientAsync("Syrup", [(sugarId, 1000m)]);
        await using (var dbContext = CreateDbContext())
        {
            // As saved before targets were kept: a buffer, and no target. Sugar has one of its own.
            await dbContext.RawMaterials.Where(m => m.Id == flourId).ExecuteUpdateAsync(
                set => set.SetProperty(m => m.CostBufferPercent, 10m).SetProperty(m => m.TargetCostBufferPercent, (decimal?)null), Cancellation);
            await dbContext.RawMaterials.Where(m => m.Id == sugarId).ExecuteUpdateAsync(
                set => set.SetProperty(m => m.CostBufferPercent, 5m).SetProperty(m => m.TargetCostBufferPercent, 8m), Cancellation);
            await DataUpgrades.RunAsync(dbContext, Cancellation);
        }

        (await TargetOfAsync(flourId)).Should().Be(10m, "what it was read as: its buffer as last saved");
        (await TargetOfAsync(sugarId)).Should().Be(8m, "one it has stays");
        (await TargetOfAsync(syrupId)).Should().BeNull("a made ingredient has no buffer of its own to aim at");

        // Made once: a buffer typed since doesn't move the target with it.
        await using (var dbContext = CreateDbContext())
        {
            await dbContext.RawMaterials.Where(m => m.Id == flourId).ExecuteUpdateAsync(
                set => set.SetProperty(m => m.TargetCostBufferPercent, (decimal?)null).SetProperty(m => m.CostBufferPercent, 12m), Cancellation);
            await DataUpgrades.RunAsync(dbContext, Cancellation);
        }

        (await TargetOfAsync(flourId)).Should().BeNull();
    }

    [Test]
    public async Task The_innovation_stage_upgrade_renames_the_stage_stored_by_its_former_name()
    {
        var testLoafId = await AddProductAsync("Test Loaf");
        var pandesalId = await AddProductAsync("Pandesal");
        await new CostingDefaultsRepository(CreateDbContextFactory()).SetAsync(new CostingDefaults { NewProductStage = ProductStage.Innovation }, Cancellation);
        await using (var dbContext = CreateDbContext())
        {
            // As stored before the rename, or by a copy of the app built before it.
            await dbContext.Database.ExecuteSqlAsync($"UPDATE products SET stage = 'ResearchAndDevelopment' WHERE id = {testLoafId}", Cancellation);
            await dbContext.Database.ExecuteSqlAsync($"UPDATE products SET stage = 'Production' WHERE id = {pandesalId}", Cancellation);
            await dbContext.Database.ExecuteSqlAsync($"UPDATE costing_defaults SET new_product_stage = 'ResearchAndDevelopment'", Cancellation);
        }

        await using (var dbContext = CreateDbContext())
        {
            (await dbContext.Products.SingleAsync(p => p.Id == testLoafId, Cancellation)).Stage.Should().Be(ProductStage.Innovation, "the former name still reads as Innovation");
            (await dbContext.CostingDefaults.SingleAsync(Cancellation)).NewProductStage.Should().Be(ProductStage.Innovation);
            await DataUpgrades.RunAsync(dbContext, Cancellation);
        }

        (await StoredAsync($"SELECT stage AS \"Value\" FROM products WHERE id = {testLoafId}")).Should().Be("Innovation");
        (await StoredAsync($"SELECT stage AS \"Value\" FROM products WHERE id = {pandesalId}")).Should().Be("Production");
        (await StoredAsync($"SELECT new_product_stage AS \"Value\" FROM costing_defaults")).Should().Be("Innovation");
        await using (var dbContext = CreateDbContext())
        {
            (await dbContext.Products.CountAsync(p => p.Stage == ProductStage.Innovation, Cancellation)).Should().Be(1, "EF's queries find it by its new name");
        }
    }

    [Test]
    public async Task The_product_folders_upgrade_files_the_products_in_a_folder_per_category_with_products_in_each_stage()
    {
        await using (var dbContext = CreateDbContext())
        {
            // As saved before folders were the user's own: each category a folder in each stage.
            var breads = new ProductCategory { Name = "Breads" };
            var cakes = new ProductCategory { Name = "Cakes" };
            var empty = new ProductCategory { Name = "Pastries" };
            dbContext.ProductCategories.AddRange(breads, cakes, empty);
            var deletedAt = new DateTime(2026, 11, 1, 9, 0, 0);
            dbContext.Products.AddRange(
                new Product { Name = "Pandesal", Stage = ProductStage.Production, Category = breads },
                new Product { Name = "Ensaymada", Stage = ProductStage.Production, Category = breads },
                new Product { Name = "Test Bun", Stage = ProductStage.Innovation, Category = breads },
                new Product { Name = "Mamon", Stage = ProductStage.Production, Category = cakes },
                new Product { Name = "Loaf", Stage = ProductStage.Production },
                new Product { Name = "Old Bread", Stage = ProductStage.Production, Category = breads, DeletedAt = deletedAt },
                new Product { Name = "Old Cake", Stage = ProductStage.Innovation, Category = cakes, DeletedAt = deletedAt });
            await dbContext.SaveChangesAsync(Cancellation);
        }

        await using (var dbContext = CreateDbContext())
        {
            await DataUpgrades.RunAsync(dbContext, Cancellation);
        }

        await using (var dbContext = CreateDbContext())
        {
            var folders = await dbContext.ProductFolders.OrderBy(f => f.Stage).ThenBy(f => f.Name).ToListAsync(Cancellation);
            folders.Select(f => (f.Stage, f.Name)).Should().Equal(
                [(ProductStage.Innovation, "Breads"), (ProductStage.Production, "Breads"), (ProductStage.Production, "Cakes")],
                "a folder for each category with a product in that stage: none for Pastries, none in Innovation for a deleted cake alone");
            folders.Should().OnlyContain(f => f.ParentId == null);

            var products = await dbContext.Products.ToListAsync(Cancellation);
            string? FolderOf(string name) =>
                folders.FirstOrDefault(f => f.Id == products.Single(p => p.Name == name).FolderId) is { } folder ? $"{folder.Stage}/{folder.Name}" : null;

            FolderOf("Pandesal").Should().Be("Production/Breads");
            FolderOf("Ensaymada").Should().Be("Production/Breads");
            FolderOf("Test Bun").Should().Be("Innovation/Breads");
            FolderOf("Mamon").Should().Be("Production/Cakes");
            FolderOf("Loaf").Should().BeNull("an uncategorized product stays at the top of its stage");
            FolderOf("Old Bread").Should().Be("Production/Breads", "a deleted one goes in its category's folder when there's one, for its restore");
            FolderOf("Old Cake").Should().BeNull();
            (await dbContext.DataUpgrades.Select(u => u.Id).ToListAsync(Cancellation)).Should().Contain("2026-11-12 product folders");
        }
    }

    [Test]
    public async Task The_brand_price_packs_upgrade_gives_each_price_the_pack_of_the_unit_it_was_in_once()
    {
        var kilogramId = await SeedUnitOfMeasureAsync("kilogram", "kg");
        var bagId = await SeedUnitOfMeasureAsync("bag", "bag");
        var trayId = await SeedUnitOfMeasureAsync("tray", "tray");
        var centimeterId = await SeedUnitOfMeasureAsync("centimeter", "cm");
        var meterId = await SeedUnitOfMeasureAsync("meter", "m");
        var rollId = await SeedUnitOfMeasureAsync("roll", "roll");
        int flourId, eggId, ribbonId;
        await using (var dbContext = CreateDbContext())
        {
            RawMaterialUnit Unit(int unitOfMeasureId, decimal baseUnitsPerUnit) => new() { UnitOfMeasureId = unitOfMeasureId, BaseUnitsPerUnit = baseUnitsPerUnit };
            var category = new RawMaterialCategory { Name = "Dry goods" };
            var bag = Unit(bagId, 25000m);
            var tray = Unit(trayId, 1500m);
            var roll = Unit(rollId, 1000m);
            var flour = new RawMaterial { Name = "Flour", Category = category, Source = RawMaterialSource.Purchased, CostPerBaseUnit = 0.05m };
            var egg = new RawMaterial { Name = "Egg", Category = category, Source = RawMaterialSource.Purchased, CostPerBaseUnit = 0.12m };
            var ribbon = new RawMaterial
            {
                Name = "Satin Ribbon", Type = RawMaterialType.Packaging, Category = new RawMaterialCategory { Name = "Ribbons" }, BaseUnitId = centimeterId,
                CostPerBaseUnit = 0.045m,
            };
            (bag.RawMaterial, tray.RawMaterial, roll.RawMaterial) = (flour, egg, ribbon);
            dbContext.RawMaterials.AddRange(flour, egg, ribbon);
            dbContext.RawMaterialUnits.AddRange(bag, tray, roll);
            await dbContext.SaveChangesAsync(Cancellation);
            (flourId, eggId, ribbonId) = (flour.Id, egg.Id, ribbon.Id);

            // As saved before packs were a price's own: in one of the material's units, or none for a price per base unit.
            dbContext.RawMaterialBrandPrices.AddRange(
                new RawMaterialBrandPrice { RawMaterialId = flourId, Brand = "Gold", UnitId = bag.Id, Price = 1250m },
                new RawMaterialBrandPrice { RawMaterialId = flourId, Brand = "Loose", Price = 0.04m },
                new RawMaterialBrandPrice { RawMaterialId = eggId, UnitId = tray.Id, Price = 180m },
                new RawMaterialBrandPrice { RawMaterialId = ribbonId, UnitId = roll.Id, Price = 45m });
            dbContext.RawMaterialPriceHistories.Add(
                new RawMaterialPriceHistory { RawMaterialId = flourId, Date = new DateOnly(2026, 11, 1), Brand = "Gold", UnitId = bag.Id, Price = 1200m });
            await dbContext.SaveChangesAsync(Cancellation);

            // The migration added each pack's size as 0.
            await dbContext.RawMaterialBrandPrices.ExecuteUpdateAsync(set => set.SetProperty(p => p.BaseUnitsPerPack, 0m).SetProperty(p => p.ContentsQuantity, 0m), Cancellation);
            await dbContext.RawMaterialPriceHistories.ExecuteUpdateAsync(set => set.SetProperty(p => p.BaseUnitsPerPack, 0m).SetProperty(p => p.ContentsQuantity, 0m), Cancellation);
        }

        await using (var dbContext = CreateDbContext())
        {
            await DataUpgrades.RunAsync(dbContext, Cancellation);
        }

        await using (var dbContext = CreateDbContext())
        {
            var prices = await dbContext.RawMaterialBrandPrices.AsNoTracking().OrderBy(p => p.Id).ToListAsync(Cancellation);
            prices.Select(p => (p.UnitId, p.PackUnitId, p.BaseUnitsPerPack, p.ContentsQuantity, p.ContentsUnitId)).Should().Equal(
                [
                    (null, bagId, 25000m, 25m, kilogramId),
                    (null, null, 1m, 1m, null),
                    (null, trayId, 1500m, 1500m, null),
                    (null, rollId, 1000m, 10m, meterId),
                ],
                "a 25 kg bag reads in kilograms, a 1,500 g tray in grams, a 1,000 cm roll in meters, and a price per gram holds one");
            var entry = await dbContext.RawMaterialPriceHistories.AsNoTracking().SingleAsync(Cancellation);
            (entry.UnitId, entry.PackUnitId, entry.BaseUnitsPerPack, entry.ContentsQuantity, entry.ContentsUnitId).Should().Be(((int?)null, (int?)bagId, 25000m, 25m, (int?)kilogramId));
            (await dbContext.RawMaterials.AsNoTracking().OrderBy(m => m.Id).Select(m => m.CostPerBaseUnit).ToListAsync(Cancellation))
                .Should().Equal([0.05m, 0.12m, 0.045m], "every pack holds what its unit did, so no cost moves");

            // Made once: a pack retyped since stays as it is.
            await dbContext.RawMaterialBrandPrices.Where(p => p.PackUnitId == bagId).ExecuteUpdateAsync(
                set => set.SetProperty(p => p.BaseUnitsPerPack, 20000m).SetProperty(p => p.ContentsQuantity, 20m), Cancellation);
            await DataUpgrades.RunAsync(dbContext, Cancellation);
            (await dbContext.RawMaterialBrandPrices.AsNoTracking().SingleAsync(p => p.PackUnitId == bagId, Cancellation)).BaseUnitsPerPack.Should().Be(20000m);
            (await dbContext.DataUpgrades.Select(u => u.Id).ToListAsync(Cancellation)).Should().Contain("2026-12-03 brand price packs");
        }
    }

    [Test]
    public async Task The_suppliers_upgrade_makes_one_supplier_per_name_typed_whatever_its_case_and_points_each_row_at_it_once()
    {
        var kept = await SupplierIdAsync("Multi-M Food Corporation");
        int flourId, sugarId;
        await using (var dbContext = CreateDbContext())
        {
            var category = new RawMaterialCategory { Name = "Dry goods" };
            var flour = new RawMaterial { Name = "Flour", Category = category, Source = RawMaterialSource.Purchased, CostPerBaseUnit = 0.05m, PreferredBrand = "Gold" };
            var sugar = new RawMaterial { Name = "Sugar", Category = category, Source = RawMaterialSource.Purchased, CostPerBaseUnit = 0.07m };
            dbContext.RawMaterials.AddRange(flour, sugar);
            await dbContext.SaveChangesAsync(Cancellation);
            (flourId, sugarId) = (flour.Id, sugar.Id);

            // As typed before suppliers were a list: spelt as each was typed, one already on the list, and one blank.
            dbContext.RawMaterialBrandPrices.AddRange(
                new RawMaterialBrandPrice { RawMaterialId = flourId, LegacySupplier = "Divisoria Trading", Brand = "Gold", Price = 0.05m },
                new RawMaterialBrandPrice { RawMaterialId = flourId, LegacySupplier = " divisoria trading ", Brand = "Silver", Price = 0.04m },
                new RawMaterialBrandPrice { RawMaterialId = sugarId, LegacySupplier = "MULTI-M FOOD CORPORATION", Price = 0.07m },
                new RawMaterialBrandPrice { RawMaterialId = sugarId, LegacySupplier = "  ", Brand = "Loose", Price = 0.06m });
            dbContext.RawMaterialPriceHistories.Add(
                new RawMaterialPriceHistory { RawMaterialId = flourId, Date = new DateOnly(2026, 12, 1), LegacySupplier = "Old Mill", Brand = "Gold", Price = 0.045m });
            await dbContext.SaveChangesAsync(Cancellation);
            await dbContext.RawMaterials.Where(m => m.Id == flourId)
                .ExecuteUpdateAsync(set => set.SetProperty(m => m.LegacyPreferredSupplier, "DIVISORIA TRADING"), Cancellation);
        }

        await using (var dbContext = CreateDbContext())
        {
            await DataUpgrades.RunAsync(dbContext, Cancellation);
        }

        await using (var dbContext = CreateDbContext())
        {
            var suppliers = await dbContext.Suppliers.AsNoTracking().OrderBy(s => s.Id).ToListAsync(Cancellation);
            suppliers.Select(s => s.Name).Should().Equal(
                ["Multi-M Food Corporation", "Divisoria Trading", "Old Mill"],
                "one per name in any case, spelt as first typed; the one already listed keeps its spelling");
            var divisoria = suppliers[1].Id;
            var oldMill = suppliers[2].Id;

            var prices = await dbContext.RawMaterialBrandPrices.AsNoTracking().OrderBy(p => p.Id).ToListAsync(Cancellation);
            prices.Select(p => (p.SupplierId, p.LegacySupplier)).Should().Equal(
                ((int?)divisoria, (string?)null), (divisoria, null), (kept, null), (null, null));
            var entry = await dbContext.RawMaterialPriceHistories.AsNoTracking().SingleAsync(Cancellation);
            (entry.SupplierId, entry.LegacySupplier).Should().Be(((int?)oldMill, (string?)null));
            var flour = await dbContext.RawMaterials.AsNoTracking().SingleAsync(m => m.Id == flourId, Cancellation);
            (flour.PreferredSupplierId, flour.LegacyPreferredSupplier, flour.PreferredBrand).Should().Be(((int?)divisoria, (string?)null, "Gold"));
            (await dbContext.RawMaterials.AsNoTracking().OrderBy(m => m.Id).Select(m => m.CostPerBaseUnit).ToListAsync(Cancellation))
                .Should().Equal([0.05m, 0.07m], "a Basis is the same supplier and brand it was, so no cost moves");

            // Made once: a supplier typed into the old column since isn't turned.
            await dbContext.RawMaterialBrandPrices.Where(p => p.RawMaterialId == sugarId && p.Brand == "Loose")
                .ExecuteUpdateAsync(set => set.SetProperty(p => p.LegacySupplier, "Late Mill"), Cancellation);
            await DataUpgrades.RunAsync(dbContext, Cancellation);
            (await dbContext.Suppliers.CountAsync(Cancellation)).Should().Be(3);
            (await dbContext.DataUpgrades.Select(u => u.Id).ToListAsync(Cancellation)).Should().Contain("2026-12-03 suppliers");
        }
    }


    [Test]
    public async Task The_suppliers_upgrade_makes_one_supplier_of_names_the_database_holds_equal_though_spelt_apart()
    {
        // "Peñafrancia" typed on a keyboard (ñ as one character) and pasted from a document in capitals (N, then the
        // tilde as a character of its own): one name to the database's case-insensitive collation, as its unique index
        // compares them, though no upper-casing in .NET makes them alike.
        const string Typed = "Peñafrancia Trading";
        const string Pasted = "PEÑAFRANCIA TRADING";
        await using (var dbContext = CreateDbContext())
        {
            var flour = new RawMaterial
            {
                Name = "Flour", Category = new RawMaterialCategory { Name = "Dry goods" }, Source = RawMaterialSource.Purchased, CostPerBaseUnit = 0.05m,
            };
            dbContext.RawMaterials.Add(flour);
            await dbContext.SaveChangesAsync(Cancellation);
            dbContext.RawMaterialBrandPrices.AddRange(
                new RawMaterialBrandPrice { RawMaterialId = flour.Id, LegacySupplier = Typed, Brand = "Gold", Price = 0.05m },
                new RawMaterialBrandPrice { RawMaterialId = flour.Id, LegacySupplier = Pasted, Brand = "Silver", Price = 0.04m });
            await dbContext.SaveChangesAsync(Cancellation);
        }

        await using (var dbContext = CreateDbContext())
        {
            await DataUpgrades.RunAsync(dbContext, Cancellation);
        }

        await using (var dbContext = CreateDbContext())
        {
            var supplier = await dbContext.Suppliers.AsNoTracking().SingleAsync(Cancellation);
            supplier.Name.Should().Be(Typed, "spelt as first typed");
            (await dbContext.RawMaterialBrandPrices.AsNoTracking().Select(p => p.SupplierId).ToListAsync(Cancellation))
                .Should().Equal([supplier.Id, supplier.Id]);
        }
    }

    [Test]
    public async Task The_packaging_line_units_upgrade_keeps_a_standard_unit_moves_any_other_into_base_units_and_runs_once()
    {
        var millimeterId = await SeedUnitOfMeasureAsync("millimeter", "mm");
        var inchId = await SeedUnitOfMeasureAsync("inch", "in");
        var rollId = await SeedUnitOfMeasureAsync("roll", "roll");
        var pieceId = await SeedUnitOfMeasureAsync("piece", "pc");
        var caseId = await SeedUnitOfMeasureAsync("case", "case");
        var millimetreId = await SeedUnitOfMeasureAsync("millimetre", "mmt");
        var roleId = await AddRoleAsync("Packaging", isPackaging: true);
        var productId = await AddProductAsync("Ensaymada");
        int tapeId, boxId, setId;
        await using (var dbContext = CreateDbContext())
        {
            RawMaterialUnit Unit(int unitOfMeasureId, decimal baseUnitsPerUnit) => new() { UnitOfMeasureId = unitOfMeasureId, BaseUnitsPerUnit = baseUnitsPerUnit };
            var category = new RawMaterialCategory { Name = "Packaging", Type = RawMaterialCategoryType.Packaging };
            var inch = Unit(inchId, 25.4m);
            var roll = Unit(rollId, 33000m);
            var @case = Unit(caseId, 100m);
            var sameSize = Unit(millimetreId, 1m);
            var tape = new RawMaterial
            {
                Name = "Scotch Tape", Type = RawMaterialType.Packaging, Category = category, BaseUnitId = millimeterId,
                CostPerBaseUnit = 0.01m, BufferedCostPerBaseUnit = 0.01m,
            };
            var box = new RawMaterial
            {
                Name = "Gift Box", Type = RawMaterialType.Packaging, Category = category, BaseUnitId = pieceId,
                CostPerBaseUnit = 30m, BufferedCostPerBaseUnit = 30m,
            };
            var set = new SubAssembly { Name = "Gift Box Set", RoleId = roleId };
            (inch.RawMaterial, roll.RawMaterial, sameSize.RawMaterial, @case.RawMaterial) = (tape, tape, tape, box);
            dbContext.AddRange(tape, box, set);
            dbContext.RawMaterialUnits.AddRange(inch, roll, sameSize, @case);
            await dbContext.SaveChangesAsync(Cancellation);
            (tapeId, boxId, setId) = (tape.Id, box.Id, set.Id);

            // As saved before alternative units were retired: tape by the inch, and a box typed as 50 products per case of 100.
            dbContext.PackagingLines.AddRange(
                new PackagingLine
                {
                    ProductId = productId, PackagingMaterialId = tapeId, LegacyUnitId = inch.Id,
                    AuthoredField = PackagingLineAuthoredField.QtyPerUnit, QtyPerUnit = 2m, UnitsPerPackagingUnit = 0.5m,
                },
                new PackagingLine
                {
                    ProductId = productId, PackagingMaterialId = boxId, LegacyUnitId = @case.Id, SortOrder = 1,
                    AuthoredField = PackagingLineAuthoredField.UnitsPerPackagingUnit, QtyPerUnit = 0.02m, UnitsPerPackagingUnit = 50m,
                },

                // A unit of the base unit's size: a line may not be in one (StandardUnitsOf), so it goes to the base unit.
                new PackagingLine
                {
                    ProductId = productId, PackagingMaterialId = tapeId, LegacyUnitId = sameSize.Id, SortOrder = 2, IsBulk = true,
                    AuthoredField = PackagingLineAuthoredField.QtyPerUnit, QtyPerUnit = 40m, UnitsPerPackagingUnit = 0.025m,
                });
            dbContext.SubAssemblyPackagingLines.AddRange(
                new SubAssemblyPackagingLine { SubAssemblyId = setId, PackagingMaterialId = tapeId, LegacyUnitId = roll.Id, QtyPerSet = 0.001m },
                new SubAssemblyPackagingLine { SubAssemblyId = setId, PackagingMaterialId = boxId, LegacyUnitId = @case.Id, QtyPerSet = 1m, SortOrder = 1 });
            await dbContext.SaveChangesAsync(Cancellation);
        }

        await using (var dbContext = CreateDbContext())
        {
            await DataUpgrades.RunAsync(dbContext, Cancellation);
        }

        await using (var dbContext = CreateDbContext())
        {
            var lines = await dbContext.PackagingLines.AsNoTracking().OrderBy(l => l.SortOrder).ToListAsync(Cancellation);
            lines.Select(l => (l.UnitOfMeasureId, l.LegacyUnitId, l.AuthoredField, l.QtyPerUnit, l.UnitsPerPackagingUnit)).Should().Equal(
                [
                    (inchId, null, PackagingLineAuthoredField.QtyPerUnit, 2m, 0.5m),
                    (null, null, PackagingLineAuthoredField.QtyPerUnit, 2m, 0.5m),
                    (null, null, PackagingLineAuthoredField.QtyPerUnit, 40m, 0.025m),
                ],
                "an inch is a standard unit of millimetres; 50 products per case of 100 is 2 pieces each; 40 of a 1 mm unit is 40 mm");
            var setLines = await dbContext.SubAssemblyPackagingLines.AsNoTracking().OrderBy(l => l.SortOrder).ToListAsync(Cancellation);
            setLines.Select(l => (l.UnitOfMeasureId, l.LegacyUnitId, l.QtyPerSet)).Should().Equal(
                [(null, null, 33m), (null, null, 100m)], "a thousandth of a 33 m roll is 33 mm, and a case 100 boxes");

            // Made once: a line given a legacy unit since isn't moved again.
            await dbContext.SubAssemblyPackagingLines.Where(l => l.PackagingMaterialId == boxId)
                .ExecuteUpdateAsync(set => set.SetProperty(l => l.LegacyUnitId, dbContext.RawMaterialUnits.Where(u => u.RawMaterialId == boxId).Select(u => (int?)u.Id).First()), Cancellation);
            await DataUpgrades.RunAsync(dbContext, Cancellation);
            (await dbContext.SubAssemblyPackagingLines.AsNoTracking().SingleAsync(l => l.PackagingMaterialId == boxId, Cancellation)).QtyPerSet.Should().Be(100m);
            (await dbContext.DataUpgrades.Select(u => u.Id).ToListAsync(Cancellation)).Should().Contain("2026-12-04 packaging line units");
        }
    }

    /// <summary>The one text <paramref name="sql"/> reads, as stored.</summary>
    private async Task<string> StoredAsync(FormattableString sql)
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.Database.SqlQuery<string>(sql).SingleAsync(Cancellation);
    }

    private async Task<decimal?> TargetOfAsync(int materialId)
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.RawMaterials.Where(m => m.Id == materialId).Select(m => m.TargetCostBufferPercent).SingleAsync(Cancellation);
    }

    private async Task<string?> SectionNameOfAsync(int subAssemblyId)
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.SubAssemblies.Where(s => s.Id == subAssemblyId).Select(s => s.SectionName).SingleAsync(Cancellation);
    }
}
