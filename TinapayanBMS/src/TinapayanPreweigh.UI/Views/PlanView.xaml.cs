using System.Windows;
using System.Windows.Controls;
using ReactiveUI;
using Syncfusion.SfSkinManager;
using TinapayanPreweigh.UI.Exporting;
using TinapayanPreweigh.UI.Printing;
using TinapayanPreweigh.UI.ViewModels;
using RxVoid = ReactiveUI.Primitives.RxVoid;

namespace TinapayanPreweigh.UI.Views;

/// <summary>
/// The Plan tab. Clear, Open over changes not saved, and Delete ask first, in a native message box. Print opens the plan
/// in the print window; Export to Excel writes the grids as they're shown (ExcelExport, from TinapayanRMS).
/// </summary>
public sealed partial class PlanView : UserControl
{
    public PlanView(PlanViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        viewModel.RegisterNativeMessageBoxHandler();
        viewModel.RegisterExcelExport(this, title => title == PlanViewModel.ResultsExportTitle
            ? [new ExcelSheet("Production Results", ResultsGrid)]
            : [new ExcelSheet("Plan", PlanGrid), new ExcelSheet("Mixing Sheet", MixesGrid), new ExcelSheet("Purchase Requisition", RequisitionGrid)]);
        viewModel.ShowPrintout.RegisterHandler(interaction =>
        {
            var owner = Window.GetWindow(this);
            var plan = interaction.Input;
            var choice = new PrintChoice("Production Plan", size => new PlanPrintLayout(plan, size));
            var window = new PrintPreviewWindow(plan.PlanName ?? "Production Plan", [choice], choice, owner is null ? new Theme("Windows11Light") : SfSkinManager.GetTheme(owner))
            {
                Owner = owner,
            };
            window.ShowDialog();
            interaction.SetOutput(RxVoid.Default);
        });
    }
}
