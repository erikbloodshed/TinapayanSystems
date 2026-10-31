using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Syncfusion.SfSkinManager;
using Syncfusion.Windows.Shared.Printing;
using TinapayanPreweigh.UI.Controls;
using TinapayanPreweigh.UI.Printing;

namespace TinapayanPreweigh.UI.Views;

/// <summary>
/// A printout previewed and printed: a recorded session's weighing sheet or labels, or a plan, the printouts on offer
/// (<see cref="PrintChoice"/>) picked under the pane. As in TinapayanRMS, the window is themed before the pane goes into it:
/// a PrintPreview already in a window when SfSkinManager themes the window throws, so whoever opens this mustn't theme it
/// again.
/// </summary>
public sealed partial class PrintPreviewWindow : AppWindow
{
    public PrintPreviewWindow(string title, IReadOnlyList<PrintChoice> choices, PrintChoice selected, Theme theme)
    {
        InitializeComponent();
        Title = $"Print: {title}";
        Heading.Text = Title;
        SfSkinManager.SetTheme(this, theme);

        // Both go with the window: disposed when it closes.
        var manager = new LayoutPrintManager(selected.LayoutFor);
        var preview = new PrintPreview(manager);
        PrintPaneFit.Apply(preview);
        PreviewHost.Content = preview;
        manager.PrintFailed += PrintFailed;

        KindBox.ItemsSource = choices;
        KindBox.SelectedItem = selected;
        KindPanel.Visibility = choices.Count > 1 ? Visibility.Visible : Visibility.Collapsed;

        // The other printout, laid out on the paper, margins and orientation already picked, from its first page.
        var shown = selected;
        void KindChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (KindBox.SelectedItem is not PrintChoice choice || ReferenceEquals(choice, shown))
            {
                return;
            }

            shown = choice;
            manager.LayOutWith(choice.LayoutFor);
            if (preview.Template?.FindName("PART_PrintPreviewAreaControl", preview) is PrintPreviewAreaControl area)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () =>
                {
                    if (area.FirstCommand.CanExecute(null))
                    {
                        area.FirstCommand.Execute(null);
                    }
                });
            }
        }

        KindBox.SelectionChanged += KindChanged;
        Closed += (_, _) =>
        {
            KindBox.SelectionChanged -= KindChanged;
            manager.PrintFailed -= PrintFailed;
            preview.Dispose();
            manager.Dispose();
        };
    }

    // The pane's Print button reports nothing when a print fails, so the window does.
    private void PrintFailed(object? sender, Exception exception) =>
        MessageBox.Show(this, $"The printout couldn't be sent to the printer. {exception.Message}", "Print", MessageBoxButton.OK, MessageBoxImage.Error);

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
