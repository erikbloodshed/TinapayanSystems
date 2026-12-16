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
    private decimal? _discount;
    private bool _percent;
    private readonly List<bool> _kinds = [];

    private IRenderedComponent<DiscountField> Render(BunitContext context, bool readOnly = false) =>
        context.Render<DiscountField>(parameters => parameters
            .Add(f => f.Value, _discount)
            .Add(f => f.ValueChanged, (decimal? v) => _discount = v)
            .Add(f => f.IsPercent, _percent)
            .Add(f => f.KindChanged, (bool percent) => { _kinds.Add(percent); _percent = percent; })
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
        field.Find(".discount-choices").ClassList.Should().Contain("open-list", "it's how the Vim keys know to give it Esc (vim.js)");
    }

    /// <summary>
    /// The line's own number typed again, which the box doesn't pass on, still opens the list: it's how a line's 3.00
    /// becomes 3 % (code review, 2026-12-17).
    /// </summary>
    [Test]
    public async Task Typing_the_number_the_line_already_has_opens_the_list_so_its_kind_can_be_switched()
    {
        await using var context = AppServices.NewContext();
        (_discount, _percent) = (3m, false);
        var field = Render(context);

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

        field.FindAll(".discount-choices").Should().BeEmpty("there's no number to read both ways");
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
        (_discount, _percent) = (3m, true);
        var percent = Render(context);
        (_discount, _percent) = (3m, false);
        var amount = Render(context);
        (_discount, _percent) = (null, true);
        var none = Render(context);

        percent.Find("input").GetAttribute("value").Should().Be("3");
        percent.Find(".field-suffix").TextContent.Should().Be("%");
        amount.Find("input").GetAttribute("value").Should().Be("3.00");
        amount.FindAll(".field-suffix").Should().BeEmpty();
        none.FindAll(".field-suffix").Should().BeEmpty("no discount shows nothing");
    }

    [Test]
    public async Task A_read_only_line_has_no_arrow_and_no_list()
    {
        await using var context = AppServices.NewContext();
        _discount = 3m;
        var field = Render(context, readOnly: true);

        await field.Find(".discount-field").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowDown", AltKey = true });

        field.FindAll(".discount-arrow").Should().BeEmpty();
        field.FindAll(".discount-choices").Should().BeEmpty();
    }
}
