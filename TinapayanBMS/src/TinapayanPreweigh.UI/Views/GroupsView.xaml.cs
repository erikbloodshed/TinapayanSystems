using System.Windows.Controls;
using TinapayanPreweigh.UI.ViewModels;

namespace TinapayanPreweigh.UI.Views;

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
