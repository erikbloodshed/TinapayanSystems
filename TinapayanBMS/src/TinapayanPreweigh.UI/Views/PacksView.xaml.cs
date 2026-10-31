using System.Windows.Controls;
using TinapayanPreweigh.UI.ViewModels;

namespace TinapayanPreweigh.UI.Views;

/// <summary>The Packs tab.</summary>
public sealed partial class PacksView : UserControl
{
    public PacksView(PacksViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
