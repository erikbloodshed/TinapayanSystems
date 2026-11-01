using System.Windows.Controls;
using BatchFlow.UI.ViewModels;

namespace BatchFlow.UI.Views;

/// <summary>The Mixes tab. A line's group is saved as soon as it's picked from the list (Controls/GridPickSaving).</summary>
public sealed partial class MixesView : UserControl
{
    public MixesView(MixesViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
