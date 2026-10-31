using System.Globalization;
using System.Reactive.Linq;
using ReactiveUI;
using TinapayanPreweigh.ApplicationCore.Interfaces;
using TinapayanPreweigh.ApplicationCore.Rms;
using TinapayanPreweigh.Domain.Entities;
using ILogger = Serilog.ILogger;
using RxVoid = ReactiveUI.Primitives.RxVoid;

namespace TinapayanPreweigh.UI.ViewModels;

/// <summary>
/// The title bar's Sync (2026-10-31): copies TinapayanRMS's recipes into this database (RmsSync), and says when the copy
/// the screens read was made. The main window syncs when it opens and when Settings closes, quietly unless it fails; the
/// button says what it copied. A sync that fails leaves the last copy as it was.
/// </summary>
public sealed class SyncViewModel : ViewModelBase
{
    private const string Context = "Couldn't sync from TinapayanRMS";

    private readonly RmsSync _sync;
    private readonly IRecipeCopyRepository _recipes;
    private readonly TimeProvider _clock;

    public SyncViewModel(RmsSync sync, IRecipeCopyRepository recipes, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _sync = sync;
        _recipes = recipes;
        _clock = clock;

        LoadCommand = ReactiveCommand.CreateFromTask(() => LoadSafelyAsync(LoadAsync));
        var idle = this.WhenAnyValue(vm => vm.IsSyncing).Select(syncing => !syncing);
        SyncCommand = ReactiveCommand.CreateFromTask(() => RunSafelyAsync(() => SyncAsync(announce: true)), idle);
        SyncQuietlyCommand = ReactiveCommand.CreateFromTask(() => RunSafelyAsync(() => SyncAsync(announce: false)), idle);
    }

    private RecipeSync? _last;
    /// <summary>The last sync that went through, any PC's; null before the first.</summary>
    public RecipeSync? Last
    {
        get => _last;
        private set
        {
            this.RaiseAndSetIfChanged(ref _last, value);
            this.RaisePropertyChanged(nameof(SyncedText));
        }
    }

    private bool _isSyncing;
    public bool IsSyncing
    {
        get => _isSyncing;
        private set
        {
            this.RaiseAndSetIfChanged(ref _isSyncing, value);
            this.RaisePropertyChanged(nameof(SyncedText));
        }
    }

    /// <summary>"Synced today, 7:42 AM · 84 mixes", "Syncing from TinapayanRMS…", or "Never synced from TinapayanRMS".</summary>
    public string SyncedText => IsSyncing
        ? "Syncing from TinapayanRMS…"
        : Last is { } last
            ? string.Create(CultureInfo.CurrentCulture, $"Synced {WhenText(last.SyncedAt)} · {Count(last.MixCount, "mix", "mixes")}")
            : "Never synced from TinapayanRMS";

    /// <summary>Reads when the copy was last made, which another PC may have done since.</summary>
    public ReactiveCommand<RxVoid, RxVoid> LoadCommand { get; }

    /// <summary>Syncs, and says what it copied.</summary>
    public ReactiveCommand<RxVoid, RxVoid> SyncCommand { get; }

    /// <summary>Syncs, saying nothing unless it fails: on opening, and after Settings.</summary>
    public ReactiveCommand<RxVoid, RxVoid> SyncQuietlyCommand { get; }

    private async Task LoadAsync() => Last = await _recipes.GetLastSyncAsync(CancellationToken.None);

    private async Task SyncAsync(bool announce)
    {
        IsSyncing = true;
        RecipeSync synced;
        try
        {
            synced = await _sync.SyncAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            ShowFailure(ex, Context);
            return;
        }
        finally
        {
            IsSyncing = false;
        }

        Last = synced;
        if (announce)
        {
            SuccessMessage =
                $"Synced from TinapayanRMS: {Count(synced.MixCount, "mix", "mixes")}, {Count(synced.IngredientCount, "ingredient", "ingredients")} and {Count(synced.ProductCount, "product", "products")}.";
        }
    }

    private static string Count(int count, string one, string many) =>
        string.Create(CultureInfo.CurrentCulture, $"{count:#,0} {(count == 1 ? one : many)}");

    /// <summary>"today, 7:42 AM", "yesterday, 5:10 PM", or "Sat 24 Oct, 7:42 AM".</summary>
    private string WhenText(DateTime at)
    {
        var today = DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);
        var day = DateOnly.FromDateTime(at);
        var time = at.ToString("t", CultureInfo.CurrentCulture);
        return day == today ? $"today, {time}"
            : day == today.AddDays(-1) ? $"yesterday, {time}"
            : $"{at.ToString("ddd d MMM", CultureInfo.CurrentCulture)}, {time}";
    }
}
