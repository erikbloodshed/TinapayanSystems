using System.Reactive.Linq;
using System.Windows;
using System.Windows.Controls;
using ReactiveUI;
using Syncfusion.SfSkinManager;
using Syncfusion.Windows.Tools.Controls;
using TinapayanPreweigh.UI.Controls;
using TinapayanPreweigh.UI.ViewModels;
using RxVoid = ReactiveUI.Primitives.RxVoid;

namespace TinapayanPreweigh.UI.Views;

public sealed partial class MainWindow : AppWindow
{
    private readonly SettingsViewModel _settings;

    // Each tab's screen LoadCommand, run whenever that tab is shown (see LoadSelectedTab), as in TinapayanRMS.
    private readonly Dictionary<TabItemExt, ReactiveCommand<RxVoid, RxVoid>> _loadCommands = [];
    private readonly HashSet<TabItemExt> _loadingTabs = [];

    public MainWindow(SettingsViewModel settings, PrepareViewModel prepare, PacksViewModel packs, MixesViewModel mixes, GroupsViewModel groups)
    {
        InitializeComponent();
        _settings = settings;

        PrepareTab.Content = new PrepareView(prepare);
        _loadCommands[PrepareTab] = prepare.LoadCommand;
        PacksTab.Content = new PacksView(packs);
        _loadCommands[PacksTab] = packs.LoadCommand;
        MixesTab.Content = new MixesView(mixes);
        _loadCommands[MixesTab] = mixes.LoadCommand;
        GroupsTab.Content = new GroupsView(groups);
        _loadCommands[GroupsTab] = groups.LoadCommand;

        // The tab shown at startup; every later switch goes through SelectionChanged.
        Loaded += (_, _) => LoadSelectedTab();
    }

    /// <summary>Opens the Settings dialog over this window, in the app's theme, then reads the shown tab again: the address may be new.</summary>
    private void SettingsButton_Click(object sender, RoutedEventArgs e)
    {
        var window = new SettingsWindow(_settings) { Owner = this };
        SfSkinManager.SetTheme(window, new Theme("Windows11Light"));
        window.ShowDialog();

        LoadSelectedTab();
    }

    private void MainTabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // SelectionChanged bubbles, so a grid or picker inside a tab raises it here too.
        if (ReferenceEquals(e.OriginalSource, MainTabControl) && IsLoaded)
        {
            LoadSelectedTab();
        }
    }

    /// <summary>
    /// Refreshes the shown tab's data, picking up what RMS, the other tabs and the other PCs changed. A refresh still running
    /// from a quick earlier visit is left to finish rather than started twice.
    /// </summary>
    private void LoadSelectedTab()
    {
        if (MainTabControl.SelectedItem is not TabItemExt tab
            || !_loadCommands.TryGetValue(tab, out var load)
            || !_loadingTabs.Add(tab))
        {
            return;
        }

        // A load shows its own failure in its screen's error toast (ViewModelBase.LoadSafelyAsync); the error handler only
        // keeps Execute's observable from throwing it a second time.
        load.Execute().Finally(() => _loadingTabs.Remove(tab)).Subscribe(_ => { }, _ => { });
    }
}
