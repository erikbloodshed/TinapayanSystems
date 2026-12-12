using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanSMS.ApplicationCore.Rules;
using TinapayanSMS.Domain.Entities;

namespace TinapayanSMS.ApplicationCore.Tests.Rules;

/// <summary>
/// A product category's code format: one run of # where the number goes, the next code the one after the highest of the
/// codes it fits, and the format a new category is offered.
/// </summary>
public class ProductCategoryRulesTests
{
    [Test]
    [MethodDataSource(nameof(NextCodes))]
    public void A_new_products_code_is_the_number_after_the_highest_code_of_its_format(string format, string[] codes, string expected) =>
        ProductCategoryRules.NextCode(format, codes).Should().Be(expected);

    public static IEnumerable<Func<(string, string[], string)>> NextCodes()
    {
        // The first is 1, padded to the run's digits.
        yield return () => ("BRD-####", [], "BRD-0001");
        yield return () => ("BRD-####", ["BRD-0001", "BRD-0007", "BRD-0003"], "BRD-0008");

        // A code in another case, or with fewer or more digits, still fits; one with more text, or none, doesn't.
        yield return () => ("BRD-####", ["brd-0012", "BRD-5", "BRD-0099X", "BRD-", "CAK-0400", "PAN-001"], "BRD-0013");
        yield return () => ("BRD-##", ["BRD-99"], "BRD-100");

        // Text after the number is kept, and the format's spaces at its ends aren't.
        yield return () => (" ##-PAN ", ["01-PAN", "02-pan"], "03-PAN");
    }

    [Test]
    public void A_blank_format_or_one_that_isnt_valid_gives_no_code()
    {
        string?[] formats = [null, " ", "BRD", "B#R#D"];

        formats.Select(f => ProductCategoryRules.NextCode(f, ["BRD-0001"])).Should().AllSatisfy(code => code.Should().BeNull());
    }

    [Test]
    [MethodDataSource(nameof(FormatRefusals))]
    public void A_code_format_that_cant_be_saved_says_what_to_put_right(string format, string message)
    {
        var save = () => ProductCategoryRules.EnsureValid(new ProductCategory { Name = "Breads", CodeFormat = format });

        save.Should().Throw<BusinessRuleException>().WithMessage(message);
    }

    public static IEnumerable<Func<(string, string)>> FormatRefusals()
    {
        yield return () => ("BRD-", "A code format has one run of # where the number goes, such as BRD-####.");
        yield return () => ("BRD-##-##", "A code format has one run of # where the number goes, such as BRD-####.");
        yield return () => ("BRD-##########", "A code format's number can have at most 9 digits.");
        yield return () => (new string('B', 28) + "###", "The code format can be at most 30 characters.");
    }

    [Test]
    public void A_category_needs_a_name_and_may_have_no_code_format()
    {
        var unnamed = () => ProductCategoryRules.EnsureValid(new ProductCategory { Name = " ", CodeFormat = "BRD-####" });
        var noFormat = () => ProductCategoryRules.EnsureValid(new ProductCategory { Name = "Breads", CodeFormat = null });

        unnamed.Should().Throw<BusinessRuleException>().WithMessage("The category's name is required.");
        noFormat.Should().NotThrow();
    }

    [Test]
    [Arguments("Breads", "BRE-####")]
    [Arguments("  ube cakes", "UBE-####")]
    [Arguments("2-in-1", "2IN-####")]
    [Arguments("—", "####")]
    public void A_new_category_is_offered_a_format_from_its_name(string name, string expected) =>
        ProductCategoryRules.SuggestFormat(name).Should().Be(expected);
}
