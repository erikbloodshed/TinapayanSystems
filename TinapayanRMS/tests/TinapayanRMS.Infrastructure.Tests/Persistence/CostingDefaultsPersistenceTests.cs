using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Infrastructure.Tests.Fixtures;
using TinapayanRMS.Tests.Common.Fixtures;

namespace TinapayanRMS.Infrastructure.Tests.Persistence;

/// <summary>
/// The stage and costing a new product and the cost buffer a new raw material start with, and the shop-wide wastage, set
/// in Settings: one row, reading as new products in Production, the costing at zero, the wastage at 3% and the buffer at
/// 10% until first saved.
/// </summary>
[NotInParallel(DatabaseCollection.D)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.D)]
public class CostingDefaultsPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private CostingDefaultsRepository CreateRepository() => new(CreateDbContextFactory());

    private static CostingDefaults Defaults(decimal labor, decimal overhead, decimal administrative, decimal margin, decimal vat, decimal wastage = 3m) =>
        new() { LaborPercent = labor, OverheadPercent = overhead, AdministrativePercent = administrative, MarkupPercent = margin, VatPercent = vat, WastagePercent = wastage };

    [Test]
    public async Task GetAsync_reads_the_costing_at_zero_and_the_wastage_at_3_percent_before_anything_is_saved()
    {
        var defaults = await CreateRepository().GetAsync(Cancellation);

        new[] { defaults.LaborPercent, defaults.OverheadPercent, defaults.AdministrativePercent, defaults.MarkupPercent, defaults.VatPercent }
            .Should().OnlyContain(p => p == 0m);
        defaults.WastagePercent.Should().Be(3m);
        defaults.NewProductStage.Should().Be(ProductStage.Production);
        defaults.CostBufferPercent.Should().Be(10m);
    }

    [Test]
    [Arguments(0)]
    [Arguments(100)]
    public async Task SetAsync_keeps_the_cost_buffer_typed_even_none(int buffer)
    {
        await CreateRepository().SetAsync(new CostingDefaults { CostBufferPercent = buffer }, Cancellation);

        (await CreateRepository().GetAsync(Cancellation)).CostBufferPercent.Should().Be(buffer, "a buffer of 0 isn't left for the store default to make 10%");
    }

    [Test]
    [Arguments(-1)]
    [Arguments(101)]
    public async Task SetAsync_refuses_a_cost_buffer_a_material_couldnt_have(int buffer)
    {
        var act = () => CreateRepository().SetAsync(new CostingDefaults { CostBufferPercent = buffer }, Cancellation);

        await act.Should().ThrowAsync<BusinessRuleException>();
    }

    [Test]
    public async Task The_Warn_Below_Markup_reads_as_none_until_saved_and_is_kept_but_never_negative()
    {
        (await CreateRepository().GetAsync(Cancellation)).MarkupFloorPercent.Should().BeNull();

        await CreateRepository().SetAsync(new CostingDefaults { MarkupFloorPercent = 28m }, Cancellation);
        (await CreateRepository().GetAsync(Cancellation)).MarkupFloorPercent.Should().Be(28m);

        var negative = () => CreateRepository().SetAsync(new CostingDefaults { MarkupFloorPercent = -1m }, Cancellation);
        await negative.Should().ThrowAsync<BusinessRuleException>().WithMessage("The Warn Below % can't be negative.");
        (await CreateRepository().GetAsync(Cancellation)).MarkupFloorPercent.Should().Be(28m);

        await CreateRepository().SetAsync(new CostingDefaults { MarkupFloorPercent = null }, Cancellation);
        (await CreateRepository().GetAsync(Cancellation)).MarkupFloorPercent.Should().BeNull("blank flags any shortfall again");
    }

    [Test]
    public async Task SetAsync_keeps_the_stage_picked_for_new_products_even_Innovation()
    {
        await CreateRepository().SetAsync(new CostingDefaults { NewProductStage = ProductStage.Innovation }, Cancellation);
        (await CreateRepository().GetAsync(Cancellation)).NewProductStage.Should().Be(
            ProductStage.Innovation, "the CLR default isn't left for the store default to make Production");

        await CreateRepository().SetAsync(new CostingDefaults { NewProductStage = ProductStage.Production }, Cancellation);
        (await CreateRepository().GetAsync(Cancellation)).NewProductStage.Should().Be(ProductStage.Production);
    }

    [Test]
    public async Task SetAsync_keeps_the_wastage_typed_even_a_first_save_of_none()
    {
        await CreateRepository().SetAsync(Defaults(0m, 0m, 0m, 0m, 0m, wastage: 0m), Cancellation);
        (await CreateRepository().GetAsync(Cancellation)).WastagePercent.Should().Be(0m, "a wastage of 0 isn't left for the store default to make 3%");

        await CreateRepository().SetAsync(Defaults(0m, 0m, 0m, 0m, 0m, wastage: 5.5m), Cancellation);
        (await CreateRepository().GetAsync(Cancellation)).WastagePercent.Should().Be(5.5m);

        await CreateRepository().SetAsync(Defaults(0m, 0m, 0m, 0m, 0m, wastage: 100m), Cancellation);
        (await CreateRepository().GetAsync(Cancellation)).WastagePercent.Should().Be(100m);
    }

    [Test]
    [Arguments(-1)]
    [Arguments(101)]
    public async Task SetAsync_refuses_a_wastage_outside_0_to_100(int wastage)
    {
        var act = () => CreateRepository().SetAsync(Defaults(0m, 0m, 0m, 0m, 0m, wastage: wastage), Cancellation);

        await act.Should().ThrowAsync<BusinessRuleException>();
    }

    [Test]
    public async Task SetAsync_saves_one_row_and_a_second_save_updates_it()
    {
        await CreateRepository().SetAsync(Defaults(25m, 10m, 5m, 40m, 12m), Cancellation);
        await CreateRepository().SetAsync(Defaults(30m, 10m, 5m, 45m, 12m), Cancellation);

        var defaults = await CreateRepository().GetAsync(Cancellation);
        (defaults.LaborPercent, defaults.OverheadPercent, defaults.AdministrativePercent, defaults.MarkupPercent, defaults.VatPercent)
            .Should().Be((30m, 10m, 5m, 45m, 12m));
        await using var dbContext = CreateDbContext();
        (await dbContext.CostingDefaults.CountAsync(Cancellation)).Should().Be(1);
    }

    [Test]
    public async Task SetAsync_refuses_a_negative_percentage()
    {
        var act = () => CreateRepository().SetAsync(Defaults(-1m, 0m, 0m, 0m, 0m), Cancellation);

        await act.Should().ThrowAsync<BusinessRuleException>();
    }

    [Test]
    public async Task The_table_holds_one_row_at_most()
    {
        await using var dbContext = CreateDbContext();
        dbContext.CostingDefaults.Add(new CostingDefaults { Id = 2 });

        var act = () => dbContext.SaveChangesAsync(Cancellation);

        await act.Should().ThrowAsync<DbUpdateException>("CK_CostingDefaults_SingleRow");
    }

    [Test]
    public async Task The_optional_raw_material_fields_are_off_until_turned_on_with_no_row_saved_before()
    {
        var before = await CreateRepository().GetAsync(Cancellation);
        (before.ShowAllergens, before.ShowTolerance).Should().Be((false, false));

        await CreateRepository().SetOptionalFieldsAsync(showAllergens: true, showTolerance: false, Cancellation);

        var after = await CreateRepository().GetAsync(Cancellation);
        (after.ShowAllergens, after.ShowTolerance).Should().Be((true, false));
        after.WastagePercent.Should().Be(CostingDefaults.DefaultWastagePercent, "the row is made with its defaults");
        after.CostBufferPercent.Should().Be(CostingDefaults.DefaultCostBufferPercent);
    }

    [Test]
    public async Task Saving_the_costing_defaults_and_the_optional_fields_leaves_the_other_as_it_was()
    {
        await CreateRepository().SetAsync(Defaults(30m, 20m, 10m, 40m, 12m), Cancellation);
        await CreateRepository().SetOptionalFieldsAsync(showAllergens: true, showTolerance: true, Cancellation);
        (await CreateRepository().GetAsync(Cancellation)).LaborPercent.Should().Be(30m, "turning a field on keeps the costing");

        await CreateRepository().SetAsync(Defaults(35m, 20m, 10m, 40m, 12m), Cancellation);

        var saved = await CreateRepository().GetAsync(Cancellation);
        (saved.ShowAllergens, saved.ShowTolerance).Should().Be((true, true), "Costing Defaults' Save leaves the fields shown as they were");
        saved.LaborPercent.Should().Be(35m);
    }
}
