using System.Reactive.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ReactiveUI;
using Syncfusion.SfSkinManager;
using Syncfusion.Windows.Tools.Controls;
using TinapayanPreweigh.UI.Controls;
using TinapayanPreweigh.UI.ViewModels;
using TinapayanPreweigh.UI.Vim;
using RxVoid = ReactiveUI.Primitives.RxVoid;

namespace TinapayanPreweigh.UI.Views;

public sealed partial class MainWindow : AppWindow, IVimHost
{
    /// <summary>How often the copy of RMS's recipes is brought up to date while the app is open (2026-10-31).</summary>
    public static readonly TimeSpan SyncEvery = TimeSpan.FromMinutes(30);

    private readonly SettingsViewModel _settings;
    private readonly KeyboardSettingsViewModel _keyboard;
    private readonly SyncViewModel _sync;

    // Each screen's tab, for the Vim command line's :prepare, :plan and the rest.
    private readonly Dictionary<AppScreen, TabItemExt> _screenTabs;

    // Each tab's screen LoadCommand, run whenever that tab is shown (see LoadSelectedTab), as in TinapayanRMS.
    private readonly Dictionary<TabItemExt, ReactiveCommand<RxVoid, RxVoid>> _loadCommands = [];
    private readonly HashSet<TabItemExt> _loadingTabs = [];

    public MainWindow(
        SettingsViewModel settings,
        KeyboardSettingsViewModel keyboard,
        SyncViewModel sync,
        PrepareViewModel prepare,
        PlanViewModel plan,
        PacksViewModel packs,
        MixesViewModel mixes,
        GroupsViewModel groups)
    {
        InitializeComponent();
        _settings = settings;
        _keyboard = keyboard;
        _sync = sync;
        DataContext = sync;
        _screenTabs = new()
        {
            [AppScreen.Prepare] = PrepareTab,
            [AppScreen.Plan] = PlanTab,
            [AppScreen.Packs] = PacksTab,
            [AppScreen.Mixes] = MixesTab,
            [AppScreen.Groups] = GroupsTab,
        };

        PrepareTab.Content = new PrepareView(prepare);
        _loadCommands[PrepareTab] = prepare.LoadCommand;
        PlanTab.Content = new PlanView(plan);
        _loadCommands[PlanTab] = plan.LoadCommand;
        PacksTab.Content = new PacksView(packs);
        _loadCommands[PacksTab] = packs.LoadCommand;
        MixesTab.Content = new MixesView(mixes);
        _loadCommands[MixesTab] = mixes.LoadCommand;
        GroupsTab.Content = new GroupsView(groups);
        _loadCommands[GroupsTab] = groups.LoadCommand;

        // Weigh this plan: the Prepare screen takes the plan, then shows it.
        plan.WeighRequested.RegisterHandler(async interaction =>
        {
            await prepare.TakePlanAsync(interaction.Input.Sheet, interaction.Input.Description, interaction.Input.MakeOn);
            MainTabControl.SelectedItem = PrepareTab;
            interaction.SetOutput(RxVoid.Default);
        });

        // A sync that went through, the button's or a quiet one, has the shown tab read the new copy.
        sync.SyncCommand.Merge(sync.SyncQuietlyCommand).Subscribe(_ => LoadSelectedTab());

        // The tab shown at startup, from the copy as it is, then a sync, which reads it again; every later switch goes
        // through SelectionChanged.
        Loaded += (_, _) =>
        {
            LoadSelectedTab();
            Run(sync.LoadCommand);
            Run(sync.SyncQuietlyCommand);
        };

        // A quiet sync every half hour, so a recipe changed in RMS reaches the screens without anyone pressing Sync.
        var timer = new DispatcherTimer { Interval = SyncEvery };
        timer.Tick += (_, _) => Run(sync.SyncQuietlyCommand);
        timer.Start();
        Closed += (_, _) => timer.Stop();
    }

    private void SettingsButton_Click(object sender, RoutedEventArgs e) => OpenSettings();

    /// <summary>
    /// Opens the Settings dialog over this window, in the app's theme, then syncs: the address may be new. The title bar's
    /// gear, and the Vim command line's <c>:settings</c>.
    /// </summary>
    public bool OpenSettings()
    {
        var window = new SettingsWindow(_settings, _keyboard) { Owner = this };
        SfSkinManager.SetTheme(window, new Theme("Windows11Light"));
        window.ShowDialog();

        Run(_sync.SyncQuietlyCommand);
        return true;
    }

    /// <summary>The Vim keys' <c>gt</c> and <c>gT</c>: the next screen's tab or the one before.</summary>
    public void StepTab(int step) => VimTabs.Step(MainTabControl, step);

    /// <summary>The command line's <c>:prepare</c>, <c>:plan</c> and the rest: the screen, with the keyboard on its tab.</summary>
    public bool ShowScreen(AppScreen screen)
    {
        if (!_screenTabs.TryGetValue(screen, out var tab))
        {
            return false;
        }

        MainTabControl.SelectedItem = tab;
        tab.Focus();
        return true;
    }

    /// <summary>The command line's <c>:sync</c>, as the title bar's Sync.</summary>
    public bool Sync()
    {
        Run(_sync.SyncCommand);
        return true;
    }

    /// <summary>The screen on show, for a command given from the tab strip.</summary>
    public FrameworkElement? CurrentScreen => (MainTabControl.SelectedItem as TabItemExt)?.Content as FrameworkElement;

    private void MainTabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // SelectionChanged bubbles, so a grid or picker inside a tab raises it here too.
        if (ReferenceEquals(e.OriginalSource, MainTabControl) && IsLoaded)
        {
            LoadSelectedTab();
        }
    }

    /// <summary>
    /// Refreshes the shown tab's data, picking up what the last sync, the other tabs and the other PCs changed. A refresh
    /// still running from a quick earlier visit is left to finish rather than started twice.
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

    /// <summary>Runs a command that shows its own failure, unless it can't run now (a sync already going).</summary>
    private static void Run(ReactiveCommand<RxVoid, RxVoid> command) =>
        command.CanExecute.Take(1).Where(can => can).SelectMany(_ => command.Execute()).Subscribe(_ => { }, _ => { });
}
