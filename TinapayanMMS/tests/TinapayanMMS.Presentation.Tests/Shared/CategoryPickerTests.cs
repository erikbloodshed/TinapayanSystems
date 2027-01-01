using AwesomeAssertions;
using TinapayanMMS.Presentation.Shared;

namespace TinapayanMMS.Presentation.Tests.Shared;

/// <summary>
/// The Category and Department pickers as the window drives them: each test is the order the events reached
/// PickField in the window, measured on 2026-12-03. The combo box answers "no pick" to a name it doesn't list (on Tab),
/// after Escape (as the box is left) and to a box rubbed out (before its empty text arrives), so only the picker's leaving
/// tells them apart: PickField then says what the box holds, and CommitAsync settles it.
/// </summary>
public class CategoryPickerTests
{
    [Test]
    public async Task A_new_name_left_with_Tab_asks_to_add_it_though_the_no_pick_came_first_and_a_cancel_changes_nothing()
    {
        var form = new Form("Breads");
        form.Picker.Begin();
        form.Text.Should().Be("Breads", "the picker starts on the category's name");

        form.Text = "Pastries";
        form.Picker.Pick(null);
        form.Category.Should().Be("Breads", "a no pick changes nothing");
        await form.Picker.CommitAsync();

        form.Asked.Should().Equal("Pastries");
        (form.Category, form.Text).Should().Be(("Breads", "Breads"), "the picker shows its category again");
        form.Changes.Should().BeEmpty("there is nothing to undo");
    }

    [Test]
    public async Task A_new_name_left_with_Tab_and_added_is_the_category()
    {
        var form = new Form("Breads") { Answer = "Pastries " };
        form.Picker.Begin();

        form.Text = "Pastr";
        form.Picker.Pick(null);
        await form.Picker.CommitAsync();

        (form.Category, form.Text).Should().Be(("Pastries", "Pastries"));
        form.Listed.Should().Contain("Pastries");
        form.Changes.Should().Equal("Pastries");
    }

    [Test]
    public async Task Escape_after_typing_a_listed_name_then_leaving_keeps_the_category_and_asks_nothing()
    {
        var form = new Form("Breads");
        form.Picker.Begin();

        form.Text = "Cakes";
        form.Picker.Pick(null);
        form.Text = "Breads";
        await form.Picker.CommitAsync();

        form.Asked.Should().BeEmpty();
        form.Category.Should().Be("Breads");
        form.Changes.Should().BeEmpty();
    }

    [Test]
    public async Task A_picker_rubbed_out_and_left_has_no_category()
    {
        var form = new Form("Breads");
        form.Picker.Begin();

        form.Picker.Pick(null);
        form.Text = "";
        form.Category.Should().Be("Breads", "the no pick came before the empty text, so it cannot tell yet");
        form.Text = "";
        await form.Picker.CommitAsync();

        form.Asked.Should().BeEmpty();
        form.Category.Should().BeNull();
        form.Changes.Should().Equal("(none)");
    }

    [Test]
    public async Task A_picker_that_cant_be_empty_rubbed_out_and_left_keeps_its_category()
    {
        var form = new Form("Breads", allowEmpty: false);
        form.Picker.Begin();

        form.Picker.Pick(null);
        form.Text = "";
        await form.Picker.CommitAsync();

        form.Asked.Should().BeEmpty();
        (form.Category, form.Text).Should().Be(("Breads", "Breads"), "a requisition always names a department");
        form.Changes.Should().BeEmpty();
    }

    [Test]
    public async Task A_category_picked_from_the_list_is_the_forms_at_once_and_leaving_settles_nothing_more()
    {
        var form = new Form("Breads");
        form.Picker.Begin();

        form.Picker.Pick("Cakes");
        (form.Category, form.Text).Should().Be(("Cakes", "Cakes"));
        form.Text = "Cakes";
        await form.Picker.CommitAsync();

        form.Asked.Should().BeEmpty();
        form.Changes.Should().Equal("Cakes");
    }

    [Test]
    public async Task A_listed_name_typed_in_any_case_and_left_picks_that_category_without_asking()
    {
        var form = new Form(null);
        form.Picker.Begin();
        form.Text.Should().BeEmpty();

        form.Text = " cAKES ";
        form.Picker.Pick(null);
        await form.Picker.CommitAsync();

        form.Asked.Should().BeEmpty();
        form.Category.Should().Be("Cakes");
    }

    /// <summary>A form's side of the picker: its category, the text typed, and the prompt, answered with <see cref="Answer"/>.</summary>
    private sealed class Form
    {
        public Form(string? category, bool allowEmpty = true)
        {
            Category = category;
            Picker = new CategoryPicker<string>(
                () => Category,
                picked =>
                {
                    // As an undo step: one that changes nothing isn't kept.
                    if (picked != Category)
                    {
                        Changes.Add(picked ?? "(none)");
                    }

                    Category = picked;
                },
                () => Listed,
                c => c,
                () => Text,
                text => Text = text,
                typed =>
                {
                    Asked.Add(typed);
                    return Task.FromResult(Answer);
                },
                name =>
                {
                    Listed.Add(name);
                    return Task.FromResult<string?>(name);
                },
                action => action(),
                _ => { },
                exception => throw exception,
                allowEmpty);
        }

        public CategoryPicker<string> Picker { get; }

        public string? Category { get; private set; }

        public string Text { get; set; } = "";

        public List<string> Listed { get; } = ["Breads", "Cakes"];

        /// <summary>What the prompt answers: the name to add, or null for Cancel.</summary>
        public string? Answer { get; init; }

        public List<string> Asked { get; } = [];

        /// <summary>Each change of the category, as the undo steps that kept one.</summary>
        public List<string> Changes { get; } = [];
    }
}
