using AwesomeAssertions;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.ApplicationCore.Validators;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Tests.Common.Fixtures;
using TinapayanRMS.UseCases.Settings;
using TinapayanRMS.UseCases.Tests.Fixtures;

namespace TinapayanRMS.UseCases.Tests.Settings;

/// <summary>
/// Settings' Units of Measure table, through what every table shares (LookupTableEditor): one Save adds, changes and
/// deletes together, a name saved in lowercase, and no two units with one name or one abbreviation, in any case.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class UnitOfMeasureEditorTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public async Task One_save_adds_changes_and_deletes_together_names_in_lowercase()
    {
        var editor = CreateEditor();
        await editor.SaveAsync(Added(new UnitOfMeasure { Name = "kilogram", Abbreviation = "kg" }, new UnitOfMeasure { Name = "Litre", Abbreviation = "L" }), Cancellation);
        var stored = await editor.GetAllAsync(Cancellation);
        var kilogram = stored.Single(u => u.Abbreviation == "kg");
        var litre = stored.Single(u => u.Abbreviation == "L");

        await editor.SaveAsync(
            new LookupTableChanges<UnitOfMeasure>(
                [new UnitOfMeasure { Name = " Gram ", Abbreviation = " g " }],
                [new UnitOfMeasure { Id = kilogram.Id, Name = "kilogram", Abbreviation = "kilo" }],
                [litre.Id]),
            Cancellation);

        (await editor.GetAllAsync(Cancellation)).Select(u => (u.Name, u.Abbreviation)).Should().Equal(("gram", "g"), ("kilogram", "kilo"));
    }

    [Test]
    public async Task A_unit_with_no_name_or_abbreviation_is_refused_before_anything_is_written()
    {
        var editor = CreateEditor();
        var changes = Added(new UnitOfMeasure { Name = "gram", Abbreviation = "g" }, new UnitOfMeasure { Name = "", Abbreviation = "kg" });

        editor.Invoking(e => e.EnsureValid(changes)).Should().Throw<BusinessRuleException>().WithMessage("Name is required.");
        await editor.Awaiting(e => e.SaveAsync(changes, Cancellation)).Should().ThrowAsync<BusinessRuleException>();
        (await editor.GetAllAsync(Cancellation)).Should().BeEmpty();
    }

    [Test]
    public async Task A_name_or_abbreviation_another_unit_has_in_any_case_is_refused()
    {
        var editor = CreateEditor();
        await editor.SaveAsync(Added(new UnitOfMeasure { Name = "kilogram", Abbreviation = "kg" }), Cancellation);

        await editor.Awaiting(e => e.SaveAsync(Added(new UnitOfMeasure { Name = "Kilogram", Abbreviation = "kilo" }), Cancellation))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("There's already a unit named 'Kilogram'. Each unit needs a name of its own.");
        await editor.Awaiting(e => e.SaveAsync(Added(new UnitOfMeasure { Name = "kilo", Abbreviation = "KG" }), Cancellation))
            .Should().ThrowAsync<BusinessRuleException>().WithMessage("There's already a unit abbreviated 'KG'. Each unit needs an abbreviation of its own.");

        (await editor.GetAllAsync(Cancellation)).Should().ContainSingle();
    }

    [Test]
    public async Task A_unit_can_take_the_name_and_abbreviation_one_deleted_in_the_same_save_had()
    {
        var editor = CreateEditor();
        await editor.SaveAsync(Added(new UnitOfMeasure { Name = "kilogram", Abbreviation = "kg" }), Cancellation);
        var kilogram = (await editor.GetAllAsync(Cancellation)).Single();

        await editor.SaveAsync(new LookupTableChanges<UnitOfMeasure>([new UnitOfMeasure { Name = "kilogram", Abbreviation = "kg" }], [], [kilogram.Id]), Cancellation);

        (await editor.GetAllAsync(Cancellation)).Should().ContainSingle().Which.Id.Should().NotBe(kilogram.Id);
    }

    private static LookupTableChanges<UnitOfMeasure> Added(params UnitOfMeasure[] units) => new(units, [], []);

    private UnitOfMeasureEditor CreateEditor() =>
        new(new UnitOfMeasureRepository(CreateDbContextFactory()), new UnitOfMeasureValidator(), CreateUnitOfWork());
}
