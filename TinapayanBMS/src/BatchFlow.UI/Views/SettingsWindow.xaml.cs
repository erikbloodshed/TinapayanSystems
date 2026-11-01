using System.Windows;
using BatchFlow.UI.Controls;
using BatchFlow.UI.ViewModels;

namespace BatchFlow.UI.Views;

public sealed partial class SettingsWindow : AppWindow
{
    public SettingsWindow(SettingsViewModel viewModel, KeyboardSettingsViewModel keyboard)
    {
        InitializeComponent();
        DataContext = viewModel;
        KeyboardCard.DataContext = keyboard;
        viewModel.LoadCommand.Execute().Subscribe();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
