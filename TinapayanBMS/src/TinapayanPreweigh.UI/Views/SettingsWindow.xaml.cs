using System.Windows;
using TinapayanPreweigh.UI.Controls;
using TinapayanPreweigh.UI.ViewModels;

namespace TinapayanPreweigh.UI.Views;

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
