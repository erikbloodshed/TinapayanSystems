using System.Windows;
using System.Windows.Controls;
using AwesomeAssertions;
using TinapayanPreweigh.UI.Tests.Fixtures;
using TinapayanPreweigh.UI.Vim;

namespace TinapayanPreweigh.UI.Tests.Vim;

/// <summary>
/// The Vim keys' mode as the keyboard goes to a dialog and comes back: a window given the keyboard back, as WPF gives it
/// back when the dialog over it closes, is in the mode it was left in, as Vim keeps a window's mode. Only reaching a field
/// afresh (a click, Tab, a hint) is to type.
/// </summary>
[Collection(OffscreenGridCollection.Name)]
public class VimKeysWindowsTests
{
    [Fact]
    public void A_field_left_in_Normal_for_a_dialog_is_in_Normal_when_the_dialog_closes()
    {
        RunWithDialog((search, _, dialogBox) =>
        {
            VimKeys.FocusInNormal(search);
            OffscreenGrid.Pump();
            VimKeys.State.Indicator.Should().Be("NORMAL");

            dialogBox.Focus();
            OffscreenGrid.Pump();
            search.Focus();
            OffscreenGrid.Pump();

            VimKeys.State.Indicator.Should().Be("NORMAL", "the keyboard came back where it was left, in the mode it was left in");
        });
    }

    [Fact]
    public void A_field_left_in_Insert_for_a_dialog_is_in_Insert_when_the_dialog_closes()
    {
        RunWithDialog((search, _, dialogBox) =>
        {
            search.Focus();
            OffscreenGrid.Pump();
            VimKeys.State.Indicator.Should().Be("INSERT");

            VimKeys.FocusInNormal(dialogBox);
            OffscreenGrid.Pump();
            VimKeys.State.Indicator.Should().Be("NORMAL");
            search.Focus();
            OffscreenGrid.Pump();

            VimKeys.State.Indicator.Should().Be("INSERT", "it was being typed into when the dialog took the keyboard");
        });
    }

    [Fact]
    public void Another_field_reached_after_the_dialog_is_to_type()
    {
        RunWithDialog((search, name, dialogBox) =>
        {
            VimKeys.FocusInNormal(search);
            OffscreenGrid.Pump();

            dialogBox.Focus();
            OffscreenGrid.Pump();
            name.Focus();
            OffscreenGrid.Pump();

            VimKeys.State.Indicator.Should().Be("INSERT", "a field reached afresh, as by a click, is to type");
        });
    }

    /// <summary>
    /// A window with a search box and a name field, and a dialog over it with a field of its own, both off-screen, with
    /// the Vim keys on. The test moves the keyboard itself: focusing the window's field again is what WPF does when the
    /// dialog closes.
    /// </summary>
    private static void RunWithDialog(Action<TextBox, TextBox, TextBox> test) =>
        StaThread.Run(() =>
        {
            var search = new TextBox();
            var name = new TextBox();
            var dialogBox = new TextBox();
            var window = OffscreenWindow(new StackPanel { Children = { search, name } });
            var dialog = OffscreenWindow(dialogBox);
            VimKeys.Register();
            VimKeys.State.IsEnabled = true;
            try
            {
                window.Show();
                dialog.Owner = window;
                dialog.Show();
                OffscreenGrid.Pump();

                test(search, name, dialogBox);
            }
            finally
            {
                VimKeys.State.IsEnabled = false;
                dialog.Close();
                window.Close();
            }
        });

    private static Window OffscreenWindow(UIElement content) => new()
    {
        Content = content,
        Width = 400,
        Height = 300,
        Left = -20000,
        Top = -20000,
        WindowStartupLocation = WindowStartupLocation.Manual,
        ShowInTaskbar = false,
    };
}
