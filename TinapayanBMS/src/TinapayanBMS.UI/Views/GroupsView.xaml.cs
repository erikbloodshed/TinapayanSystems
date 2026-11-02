using System.Windows.Controls;
using TinapayanBMS.UI.ViewModels;

namespace TinapayanBMS.UI.Views;

/// <summary>The Groups tab. Delete asks first, in a native message box.</summary>
public sealed partial class GroupsView : UserControl
{
    public GroupsView(GroupsViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        viewModel.RegisterNativeMessageBoxHandler();
    }
}
