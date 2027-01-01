using AwesomeAssertions;
using Microsoft.AspNetCore.Components.Web;
using TinapayanMMS.Components.Shared;
using TinapayanMMS.Components.Tests.Fixtures;

namespace TinapayanMMS.Components.Tests.Shared;

/// <summary>
/// DiscountField, a purchase order line's discount: each key typed opens a list of both readings of what the box holds,
/// "3 %" and "3.00", and the kind changes only when one is picked, never by typing on or leaving.
/// </summary>
public class DiscountFieldTests
{
    // What the line is told: the last number the field passed on, and each kind picked.
    private decimal? _discount;
    private readonly List<bool> _kinds = [];

    /// <summary>The field on a line whose discount is <paramref name="discount"/>, a percentage when <paramref name="percent"/>.</summary>
    private IRenderedComponent<DiscountField> Render(BunitContext context, decimal? discount = null, bool percent = false, bool readOnly = false) =>
        context.Render<DiscountField>(parameters => parameters
            .Add(f => f.Value, discount)
            .Add(f => f.ValueChanged, (decimal? v) => _discount = v)
            .Add(f => f.IsPercent, percent)
            .Add(f => f.KindChanged, (bool picked) => _kinds.Add(picked))
            .Add(f => f.ReadOnly, readOnly));

    private static async Task TypeAsync(IRenderedComponent<DiscountField> field, string text)
    {
        var input = field.Find("input");
        await input.TriggerEventAsync("onfocusin", new FocusEventArgs());
        await input.FocusAsync(new FocusEventArgs());
        await input.InputAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = text });
    }

    private static List<string> Choices(IRenderedComponent<DiscountField> field) =>
        [.. field.FindAll(".discount-choice").Select(choice => choice.TextContent + (choice.ClassList.Contains("highlighted") ? " *" : ""))];

    [Test]
    public async Task A_number_typed_lists_it_as_a_percentage_and_as_an_amount_the_lines_own_kind_highlighted()
    {
        await using var context = AppServices.NewContext();
        var field = Render(context);

        await TypeAsync(field, "3");

        _discount.Should().Be(3m);
        Choices(field).Should().Equal("3 %", "3.00 *");
        _kinds.Should().BeEmpty("typing picks nothing");
        field.Find(".discount-choices").ClassList.Should().Contain("open-list", "it is how the Vim keys know to give it Esc (vim.js)");
    }

    /// <summary>
    /// The line's own number typed again, which the box doesn't pass on, still opens the list: it's how a line's 3.00
    /// becomes 3 % (code review, 2026-12-17).
    /// </summary>
    [Test]
    public async Task Typing_the_number_the_line_already_has_opens_the_list_so_its_kind_can_be_switched()
    {
        await using var context = AppServices.NewContext();
        var field = Render(context, 3m);

        await TypeAsync(field, "3");
        Choices(field).Should().Equal("3 %", "3.00 *");
        await field.Find(".discount-field").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowDown" });
        await field.Find(".discount-field").KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });

        _kinds.Should().Equal(true);
    }

    /// <summary>A number the box passes on only once it's left ("2.", "1.50") opens the list as it's typed, on what it makes so far.</summary>
    [Test]
    [Arguments("2.", "2 %", "2.00 *")]
    [Arguments("1.50", "1.5 %", "1.50 *")]
    public async Task A_number_still_being_typed_lists_what_it_makes_so_far(string typed, string percent, string amount)
    {
        await using var context = AppServices.NewContext();
        var field = Render(context);

        await TypeAsync(field, typed);

        Choices(field).Should().Equal(percent, amount);
    }

    [Test]
    public async Task Emptying_the_box_closes_the_list()
    {
        await using var context = AppServices.NewContext();
        var field = Render(context);
        await TypeAsync(field, "3");

        await field.Find("input").InputAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "" });

        field.FindAll(".discount-choices").Should().BeEmpty("there is no number to read both ways");
    }

    /// <summary>
    /// Enter picks and closes the list, and the box then lands the "2." it held, by the change Enter raises: the list
    /// stays closed, as it opens only on a key typed.
    /// </summary>
    [Test]
    public async Task The_number_Enter_lands_after_picking_doesnt_open_the_list_again()
    {
        await using var context = AppServices.NewContext();
        var field = Render(context);
        await TypeAsync(field, "2.");

        await field.Find(".discount-field").KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });
        await field.Find("input").ChangeAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "2." });

        _discount.Should().Be(2m);
        field.FindAll(".discount-choices").Should().BeEmpty();
        _kinds.Should().BeEmpty();
    }

    [Test]
    public async Task Clicking_a_reading_picks_its_kind_and_closes_the_list()
    {
        await using var context = AppServices.NewContext();
        var field = Render(context);
        await TypeAsync(field, "3");

        await field.FindAll(".discount-choice")[0].TriggerEventAsync("onmousedown", new MouseEventArgs());

        _kinds.Should().Equal(true);
        field.FindAll(".discount-choices").Should().BeEmpty();
    }

    [Test]
    public async Task Down_then_Enter_picks_the_other_kind_and_Tab_alone_keeps_the_lines()
    {
        await using var context = AppServices.NewContext();
        var field = Render(context);
        await TypeAsync(field, "3");

        await field.Find(".discount-field").KeyDownAsync(new KeyboardEventArgs { Key = "Tab" });
        _kinds.Should().BeEmpty("the highlighted reading was the line's own kind");

        await TypeAsync(field, "5");
        await field.Find(".discount-field").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowDown" });
        Choices(field).Should().Equal("5 % *", "5.00");
        await field.Find(".discount-field").KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });

        _kinds.Should().Equal(true);
    }

    [Test]
    public async Task A_percent_sign_typed_makes_it_a_percentage_and_Escape_picks_nothing()
    {
        await using var context = AppServices.NewContext();
        var field = Render(context);
        await TypeAsync(field, "4");

        await field.Find(".discount-field").KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });
        field.FindAll(".discount-choices").Should().BeEmpty();
        _kinds.Should().BeEmpty();

        await field.Find(".discount-field").KeyDownAsync(new KeyboardEventArgs { Key = "%" });
        _kinds.Should().Equal(true);
    }

    [Test]
    public async Task Leaving_the_box_closes_the_list_and_picks_nothing()
    {
        await using var context = AppServices.NewContext();
        var field = Render(context);
        await TypeAsync(field, "3");

        await field.Find("input").TriggerEventAsync("onfocusout", new FocusEventArgs());

        field.FindAll(".discount-choices").Should().BeEmpty();
        _kinds.Should().BeEmpty();
    }

    [Test]
    public async Task At_rest_a_percentage_shows_its_sign_and_an_amount_its_two_decimals()
    {
        await using var context = AppServices.NewContext();
        var asPercent = Render(context, 3m, percent: true);
        var asAmount = Render(context, 3m);
        var none = Render(context, null, percent: true);

        asPercent.Find("input").GetAttribute("value").Should().Be("3");
        asPercent.Find(".field-suffix").TextContent.Should().Be("%");
        asAmount.Find("input").GetAttribute("value").Should().Be("3.00");
        asAmount.FindAll(".field-suffix").Should().BeEmpty();
        none.FindAll(".field-suffix").Should().BeEmpty("no discount shows nothing");
    }

    /// <summary>
    /// An amount shows the decimals it has, up to the four an order keeps, as the printed order does: rounded to two,
    /// the cell and its list said 0.13 where the line's amount went by 0.125 (code review, 2026-12-17).
    /// </summary>
    [Test]
    public async Task An_amount_shows_the_decimals_it_has_up_to_four_as_the_printout_does()
    {
        await using var context = AppServices.NewContext();
        var eighth = Render(context, 0.125m);
        var third = Render(context, 3.3333m);
        var typed = Render(context);

        await TypeAsync(typed, "0.125");

        eighth.Find("input").GetAttribute("value").Should().Be("0.125");
        third.Find("input").GetAttribute("value").Should().Be("3.3333");
        Choices(typed).Should().Equal("0.125 %", "0.125 *");
    }

    /// <summary>On a line of 3.3333 %, the list offers the amount with all four decimals, the figure it would become, not 3.33.</summary>
    [Test]
    public async Task The_list_on_a_percentage_offers_the_amount_with_all_its_decimals()
    {
        await using var context = AppServices.NewContext();
        var field = Render(context, 3.3333m, percent: true);
        await field.Find("input").TriggerEventAsync("onfocusin", new FocusEventArgs());

        await field.Find(".discount-arrow").TriggerEventAsync("onmousedown", new MouseEventArgs());

        Choices(field).Should().Equal("3.3333 % *", "3.3333");
    }

    [Test]
    public async Task A_read_only_line_has_no_arrow_and_no_list()
    {
        await using var context = AppServices.NewContext();
        var field = Render(context, 3m, readOnly: true);

        await field.Find(".discount-field").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowDown", AltKey = true });

        field.FindAll(".discount-arrow").Should().BeEmpty();
        field.FindAll(".discount-choices").Should().BeEmpty();
    }
}
