using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Rules;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Mms;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Infrastructure.Tests.Fixtures;
using TinapayanRMS.Tests.Common.Fixtures;

namespace TinapayanRMS.Infrastructure.Tests.Persistence;

/// <summary>Brand prices matched to TinapayanMMS's items (docs/adr/0029): kept by a Save, one material an item, and its prices taken.</summary>
[NotInParallel(DatabaseCollection.D)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.D)]
public class MmsPricePersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly MmsMatch Swan = new(5, 7, "Flour, Swan · Mill", "kg", 1000m, true);

    private Task<int> SaveAsync(string name, params BrandPriceEntry[] prices) => SaveAsync(0, name, prices);

    private async Task<int> SaveAsync(int id, string name, BrandPriceEntry[] prices)
    {
        await using var dbContext = CreateDbContext();
        var category = await dbContext.RawMaterialCategories.FirstOrDefaultAsync(Cancellation) ?? new RawMaterialCategory { Name = "Dry Goods" };
        if (category.Id == 0)
        {
            dbContext.RawMaterialCategories.Add(category);
            await dbContext.SaveChangesAsync(Cancellation);
        }

        return await new RawMaterialRepository(CreateDbContextFactory()).SaveAsync(new RawMaterial { Id = id, Name = name, CategoryId = category.Id }, prices, null, Cancellation);
    }

    [Test]
    public async Task A_match_is_kept_by_a_save_and_an_item_belongs_to_one_material()
    {
        var kilogram = await GetOrCreateUnitOfMeasureAsync("kilogram", "kg");
        var flour = await SaveAsync("Flour", new BrandPriceEntry(null, "Swan", kilogram, 1m, kilogram, 50m, Swan), new BrandPriceEntry(null, "Family", kilogram, 1m, kilogram, 48m));

        var elsewhere = () => SaveAsync("Cake Flour", new BrandPriceEntry(null, null, kilogram, 1m, kilogram, 50m, Swan with { SupplierId = 8 }));

        (await CreateBrandPriceRepository().GetForRawMaterialAsync(flour, Cancellation)).Select(MmsMatch.Of).Should().Equal(Swan, null);
        (await elsewhere.Should().ThrowAsync<BusinessRuleException>()).WithMessage("\"Flour, Swan · Mill\" is matched to Flour already*");
        await SaveAsync("Flour from two suppliers", new BrandPriceEntry(null, "A", kilogram, 1m, kilogram, 50m, Swan with { ItemId = 6 }), new BrandPriceEntry(null, "B", kilogram, 1m, kilogram, 51m, Swan with { ItemId = 6, SupplierId = 8 }));
    }

    [Test]
    public async Task Accepted_prices_move_the_costs_made_of_them_and_the_history_and_leave_the_buffered_cost()
    {
        var kilogram = await GetOrCreateUnitOfMeasureAsync("kilogram", "kg");
        var flour = await SaveAsync("Flour", new BrandPriceEntry(null, "Swan", kilogram, 1m, kilogram, 50m, Swan));
        var sugar = await SaveAsync("Sugar", new BrandPriceEntry(null, "White", kilogram, 1m, kilogram, 80m, Swan with { ItemId = 6 }));
        var sponge = await AddMadeIngredientAsync("Sponge", [(flour, 500m), (sugar, 500m)]);
        var prices = await CreateBrandPriceRepository().GetAllAsync(Cancellation);
        var buffered = await BufferedAsync(flour);

        await CreateBrandPriceRepository().AcceptPricesAsync([new(Row(prices, flour), 50m, 60m), new(Row(prices, sugar), 80m, 100m, 380m)], Cancellation);

        (await CostAsync(flour), await CostAsync(sugar), await CostAsync(sponge)).Should().Be((0.06m, 0.1m, 0.08m));
        (await BufferedAsync(flour)).Should().Be(buffered, "it stays until someone puts the buffer back");
        (await new RawMaterialPriceHistoryRepository(CreateDbContextFactory()).GetForRawMaterialAsync(flour, Cancellation)).Select(h => h.Price).Should().BeEquivalentTo([50m, 60m]);
        MmsMatch.Of((await CreateBrandPriceRepository().GetForRawMaterialAsync(flour, Cancellation)).Single()).Should().Be(Swan);
        MmsMatch.Of((await CreateBrandPriceRepository().GetForRawMaterialAsync(sugar, Cancellation)).Single()).Should().Be(Swan with { ItemId = 6, UnitSize = 380m }, "the amount its price was worked out with");
    }

    [Test]
    public async Task A_tin_that_holds_more_now_takes_its_contents_with_its_price_unless_another_price_is_for_that_pack()
    {
        var kilogram = await GetOrCreateUnitOfMeasureAsync("kilogram", "kg");
        var tin = await GetOrCreateUnitOfMeasureAsync("tin", "tin");
        var tins = new MmsMatch(8, 7, "Milk · Mill", "tin", 360m, true);
        var milk = await SaveAsync("Milk", new BrandPriceEntry(null, "Alaska", tin, 0.36m, kilogram, 56m, tins));
        var cream = await SaveAsync("Cream", new BrandPriceEntry(null, "Nestle", tin, 360m, null, 56m, tins with { ItemId = 9 }), new BrandPriceEntry(null, "Nestle", tin, 400m, null, 60m));
        var prices = await CreateBrandPriceRepository().GetAllAsync(Cancellation);

        await CreateBrandPriceRepository().AcceptPricesAsync([new(Row(prices, milk), 56m, 60m, 400m, 0.4m)], Cancellation);
        var twice = () => CreateBrandPriceRepository().AcceptPricesAsync([new(prices.Single(p => p.RawMaterialId == cream && p.MmsItemId == 9).Id, 56m, 60m, 400m, 400m)], Cancellation);
        await twice.Should().ThrowAsync<BusinessRuleException>().WithMessage("'Nestle' is priced twice for the same pack*");

        var saved = (await CreateBrandPriceRepository().GetForRawMaterialAsync(milk, Cancellation)).Single();
        (saved.ContentsQuantity, saved.BaseUnitsPerPack, saved.MmsUnitSize, await CostAsync(milk)).Should().Be((0.4m, 400m, 400m, 0.15m));
        (await CreateBrandPriceRepository().GetForRawMaterialAsync(cream, Cancellation)).Select(p => p.BaseUnitsPerPack).Should().BeEquivalentTo([360m, 400m]);
    }

    [Test]
    public async Task One_changed_since_refuses_them_all()
    {
        var kilogram = await GetOrCreateUnitOfMeasureAsync("kilogram", "kg");
        var flour = await SaveAsync("Flour", new BrandPriceEntry(null, "Swan", kilogram, 1m, kilogram, 50m, Swan));
        var sugar = await SaveAsync("Sugar", new BrandPriceEntry(null, "White", kilogram, 1m, kilogram, 80m, Swan with { ItemId = 6 }));
        var prices = await CreateBrandPriceRepository().GetAllAsync(Cancellation);

        var changed = () => CreateBrandPriceRepository().AcceptPricesAsync([new(Row(prices, flour), 50m, 60m), new(Row(prices, sugar), 79m, 100m)], Cancellation);
        await changed.Should().ThrowAsync<BusinessRuleException>();
        await SaveAsync(sugar, "Sugar", [new BrandPriceEntry(null, "White", kilogram, 1m, kilogram, 80m)]);
        var gone = () => CreateBrandPriceRepository().AcceptPricesAsync([new(Row(prices, flour), 50m, 60m), new(Row(prices, sugar), 80m, 100m)], Cancellation);
        await gone.Should().ThrowAsync<BusinessRuleException>();

        (await CostAsync(flour), await CostAsync(sugar)).Should().Be((0.05m, 0.08m));
    }

    private static int Row(IReadOnlyList<RawMaterialBrandPrice> prices, int material) => prices.Single(p => p.RawMaterialId == material).Id;

    private async Task<decimal> CostAsync(int id)
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.RawMaterials.Where(m => m.Id == id).Select(m => m.CostPerBaseUnit).SingleAsync(Cancellation);
    }

    private async Task<decimal> BufferedAsync(int id)
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.RawMaterials.Where(m => m.Id == id).Select(m => m.BufferedCostPerBaseUnit).SingleAsync(Cancellation);
    }
}
