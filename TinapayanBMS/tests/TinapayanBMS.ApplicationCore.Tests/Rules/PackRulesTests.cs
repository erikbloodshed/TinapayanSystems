using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.ApplicationCore.Tests.Rules;

public class PackRulesTests
{
    private static readonly DateTime Weighed = new(2026, 11, 2, 5, 30, 0);

    private static readonly ComponentGroup Main = new() { Id = 1, Name = "Main", SortOrder = 1 };
    private static readonly ComponentGroup Wet = new() { Id = 3, Name = "Wet", SortOrder = 3, UseByHours = 12 };

    private static readonly WeighLine Flour = new(1, "Flour", 1000m);
    private static readonly WeighLine Yeast = new(2, "Yeast", 15m);
    private static readonly WeighLine Milk = new(3, "Milk", 450m);

    // Each row a new array, through a Func: TUnit hands one test's arguments to no other (TUnit0046). Decimals as m
    // literals, never doubles an attribute would carry.
    public static IEnumerable<Func<(decimal Batches, decimal[] Expected)>> Fractions() =>
    [
        () => (1m, [1m]),
        () => (2m, [1m, 1m]),
        () => (2.5m, [1m, 1m, 0.5m]),
        () => (0.5m, [0.5m]),
    ];

    [Test]
    [MethodDataSource(nameof(Fractions))]
    public void Batches_are_weighed_whole_with_a_half_batch_last(decimal batches, decimal[] expected)
    {
        PackRules.BatchFractions("Pandesal Dough", batches).Should().Equal(expected);
    }

    public static IEnumerable<decimal> NotBatches() => [0m, -1m, 1.25m];

    [Test]
    [MethodDataSource(nameof(NotBatches))]
    public void Anything_but_whole_batches_and_a_half_is_refused(decimal batches)
    {
        var refused = () => PackRules.BatchFractions("Pandesal Dough", batches);

        refused.Should().Throw<BusinessRuleException>().WithMessage("Pandesal Dough: weigh whole batches, or a half batch on top, *");
    }

    [Test]
    public void Each_batch_has_a_pack_for_each_group_a_half_batch_weighing_half_of_every_line()
    {
        var mix = new WorksheetMix(7, "Pandesal Dough", "Dough", 1.5m, [Flour, Yeast, Milk]);
        IReadOnlyList<GroupedLines> split = [new(Main, [Flour, Yeast]), new(Wet, [Milk])];

        var packs = PackRules.PacksFor(mix, split, Weighed);

        packs.Select(p => (p.BatchNumber, p.BatchFraction, p.GroupName, p.TotalGrams)).Should().Equal(
            (1, 1m, "Main", 1015m), (1, 1m, "Wet", 450m), (2, 0.5m, "Main", 507.5m), (2, 0.5m, "Wet", 225m));
        packs[2].Lines.Select(l => (l.IngredientName, l.Grams, l.SortOrder)).Should().Equal(("Flour", 500m, 0), ("Yeast", 7.5m, 1));
        packs.Should().AllSatisfy(p =>
        {
            p.RmsSubAssemblyId.Should().Be(7);
            p.MixName.Should().Be("Pandesal Dough");
            p.RoleName.Should().Be("Dough");
            p.PreparedAt.Should().Be(Weighed);
            p.Status.Should().Be(PackStatus.OnHand);
        });
    }

    [Test]
    public void A_pack_is_used_by_its_groups_hours_after_weighing_or_never_runs_out_without_them()
    {
        var packs = PackRules.PacksFor(
            new WorksheetMix(7, "Pandesal Dough", "Dough", 1m, [Flour, Milk]), [new(Main, [Flour]), new(Wet, [Milk])], Weighed);

        packs.Select(p => p.UseBy).Should().Equal(null, new DateTime(2026, 11, 2, 17, 30, 0));
    }

    [Test]
    public void An_ingredient_split_between_groups_is_in_each_of_their_packs()
    {
        var mix = new WorksheetMix(7, "Pandesal Dough", "Dough", 1m, [Flour, Milk]);

        var packs = PackRules.PacksFor(mix, [new(Main, [Flour, Milk with { Grams = 300m }]), new(Wet, [Milk with { Grams = 150m }])], Weighed);

        packs.Select(p => p.Lines.Select(l => (l.IngredientName, l.Grams)).ToList()).Should().BeEquivalentTo(
            [new[] { ("Flour", 1000m), ("Milk", 300m) }, new[] { ("Milk", 150m) }], options => options.WithStrictOrdering());
        packs.Select(p => p.TotalGrams).Should().Equal(1300m, 150m);
    }

    [Test]
    [Arguments(null)]
    [Arguments("   ")]
    public void A_discard_needs_a_reason(string? reason)
    {
        var refused = () => PackRules.DiscardReason(reason);

        refused.Should().Throw<BusinessRuleException>().WithMessage("Specify why the pack is being discarded.");
    }

    [Test]
    public void A_discards_reason_is_trimmed()
    {
        PackRules.DiscardReason("  dropped on the floor ").Should().Be("dropped on the floor");
    }

    public static IEnumerable<(PackStatus Status, int? UseByHours, int HoursLater, PackUrgency Expected)> Urgencies() =>
    [
        // A 12-hour pack weighed at 5:30, looked at so many hours later.
        (PackStatus.OnHand, 12, 1, PackUrgency.None),
        (PackStatus.OnHand, 12, 10, PackUrgency.DueSoon),
        (PackStatus.OnHand, 12, 12, PackUrgency.Expired),
        (PackStatus.OnHand, 12, 20, PackUrgency.Expired),
        (PackStatus.OnHand, null, 200, PackUrgency.None),
        (PackStatus.Used, 12, 20, PackUrgency.None),
    ];

    [Test]
    [MethodDataSource(nameof(Urgencies))]
    public void A_pack_on_hand_is_due_soon_in_its_last_two_hours_and_expired_after(PackStatus status, int? useByHours, int hoursLater, PackUrgency expected)
    {
        var pack = new Pack { Status = status, PreparedAt = Weighed, UseBy = PackRules.UseBy(Weighed, useByHours) };

        PackRules.UrgencyOf(pack, Weighed.AddHours(hoursLater)).Should().Be(expected);
    }

    [Test]
    public void A_batch_counts_as_complete_only_while_every_one_of_its_packs_is_on_hand()
    {
        static Pack Of(int session, int batch, decimal fraction, PackStatus status) =>
            new() { PrepSessionId = session, RmsSubAssemblyId = 7, MixName = "Pandesal Dough", BatchNumber = batch, BatchFraction = fraction, Status = status };

        Pack[] packs =
        [
            Of(1, 1, 1m, PackStatus.OnHand), Of(1, 1, 1m, PackStatus.OnHand),
            Of(1, 2, 1m, PackStatus.OnHand), Of(1, 2, 1m, PackStatus.Used),
            Of(1, 3, 0.5m, PackStatus.OnHand), Of(1, 3, 0.5m, PackStatus.OnHand),
            Of(2, 1, 1m, PackStatus.OnHand), Of(2, 1, 1m, PackStatus.OnHand),
        ];

        PackRules.CompleteBatches(packs).Should().Be(2.5m);
    }
}
