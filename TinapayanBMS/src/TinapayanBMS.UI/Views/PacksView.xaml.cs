using System.Windows.Controls;
using TinapayanBMS.UI.ViewModels;

namespace TinapayanBMS.UI.Views;

/// <summary>The Packs tab.</summary>
public sealed partial class PacksView : UserControl
{
    public PacksView(PacksViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
