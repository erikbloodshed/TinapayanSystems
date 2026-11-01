using System.Windows.Controls;
using BatchFlow.UI.ViewModels;

namespace BatchFlow.UI.Views;

/// <summary>The Packs tab.</summary>
public sealed partial class PacksView : UserControl
{
    public PacksView(PacksViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
