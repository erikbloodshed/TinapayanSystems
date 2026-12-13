using Tinapayan.Shared.Presentation.Screens;

namespace TinapayanSMS.Presentation.App;

/// <summary>
/// The window's title, which Windows shows on the taskbar and in Alt+Tab, and the title bar's heading: the title in
/// capitals. As TinapayanRMS's.
/// </summary>
public sealed class MainWindowState : ObservableState
{
    private string _title = "Tinapayan Festival Bakeshoppe — Sales Orders";

    public string Title
    {
        get => _title;
        set => RaiseAndSetIfChanged(ref _title, value);
    }

    public string Heading => Title.ToUpperInvariant();
}
