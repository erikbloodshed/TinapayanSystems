using System.Windows;
using System.Windows.Controls;
using ReactiveUI;
using Syncfusion.SfSkinManager;
using TinapayanPreweigh.UI.Printing;
using TinapayanPreweigh.UI.ViewModels;
using RxVoid = ReactiveUI.Primitives.RxVoid;

namespace TinapayanPreweigh.UI.Views;

/// <summary>The Prepare tab. Record Packs asks first, in a native message box, then opens the printout over the main window.</summary>
public sealed partial class PrepareView : UserControl
{
    public PrepareView(PrepareViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        viewModel.RegisterNativeMessageBoxHandler();
        viewModel.ShowPrintout.RegisterHandler(interaction =>
        {
            var owner = Window.GetWindow(this);
            var session = interaction.Input;
            PrintChoice[] choices =
            [
                new("Weighing sheet", size => new PackPrintLayout(session, PackPrintKind.Sheet, size)),
                new("Labels", size => new PackPrintLayout(session, PackPrintKind.Labels, size)),
            ];
            var window = new PrintPreviewWindow(session.SourceDescription, choices, choices[0], owner is null ? new Theme("Windows11Light") : SfSkinManager.GetTheme(owner))
            {
                Owner = owner,
            };
            window.ShowDialog();
            interaction.SetOutput(RxVoid.Default);
        });
    }
}
