using System.Diagnostics.CodeAnalysis;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Presentation.Screens;

namespace TinapayanMMS.Presentation.App;

/// <summary>
/// The window's title, which Windows shows on the taskbar and in Alt+Tab, and the title bar's heading: the title in
/// capitals. It starts with the company's name (Settings → Company), which PrintPage gives it each time it's read. The name is
/// remembered on this PC as well, for the title before anyone has signed in.
/// </summary>
public sealed class MainWindowState(IViewStateStore viewState) : ObservableState
{
    /// <summary>The company's name until one is saved.</summary>
    public const string DefaultCompanyName = "Tinapayan Festival Bakeshoppe";

    /// <summary>The view-state key the name is remembered under, as a list of one.</summary>
    public const string CompanyNameKey = "company-name";

    private string _companyName = viewState.ReadList(CompanyNameKey) is [{ Length: > 0 } name] ? name : DefaultCompanyName;

    /// <summary>The company's name; set to null, the one there is until one is saved.</summary>
    [AllowNull]
    public string CompanyName
    {
        get => _companyName;
        set
        {
            if (RaiseAndSetIfChanged(ref _companyName, value ?? DefaultCompanyName))
            {
                viewState.WriteList(CompanyNameKey, [_companyName]);
                RaisePropertyChanged(nameof(Title));
                RaisePropertyChanged(nameof(Heading));
            }
        }
    }

    public string Title => $"{CompanyName} — Materials Management";

    public string Heading => Title.ToUpperInvariant();
}
