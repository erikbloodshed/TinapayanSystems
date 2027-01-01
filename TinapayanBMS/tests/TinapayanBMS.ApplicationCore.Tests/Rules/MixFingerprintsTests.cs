using AwesomeAssertions;
using TinapayanBMS.ApplicationCore.Rules;

namespace TinapayanBMS.ApplicationCore.Tests.Rules;

public class MixFingerprintsTests
{
    [Test]
    public void A_recipe_has_one_fingerprint_whatever_order_its_lines_come_in_and_a_change_of_grams_another()
    {
        var recipe = MixFingerprints.Of([(1, 1000m), (2, 600m)]);

        recipe.Should().HaveLength(MixFingerprints.Length);
        MixFingerprints.Of([(2, 600.0m), (1, 1000m)]).Should().Be(recipe, "trailing zeros and order are not a change");
        MixFingerprints.Of([(1, 1000m), (2, 650m)]).Should().NotBe(recipe);
        MixFingerprints.Of([(1, 1000m), (3, 600m)]).Should().NotBe(recipe);
    }

    [Test]
    public void A_pack_is_told_only_when_the_recipe_it_was_weighed_to_has_changed_or_gone()
    {
        var recipe = MixFingerprints.Of([(1, 1000m)]);

        MixFingerprints.ChangeOf(recipe, recipe).Should().BeNull();
        MixFingerprints.ChangeOf(null, recipe).Should().BeNull("a pack weighed before fingerprints were kept cannot tell");
        MixFingerprints.ChangeOf(recipe, null).Should().Be("Its mix is no longer in TinapayanRMS.");
        MixFingerprints.ChangeOf(recipe, MixFingerprints.Of([(1, 900m)])).Should().StartWith("Its mix has changed in TinapayanRMS");
    }
}
