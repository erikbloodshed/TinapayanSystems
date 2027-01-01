using System.Globalization;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.ApplicationCore.Sms;
using TinapayanBMS.Domain.Entities;
using ILogger = Serilog.ILogger;

namespace TinapayanBMS.Presentation.App;

/// <summary>
/// The copy of TinapayanRMS's recipes the screens read, and the syncs that bring it up to date (<see cref="RmsSync"/>): at
/// the start and every 30 minutes (StartupTasks), after Settings' Save and Test, and by the title bar's Sync, which says
/// what it copied. One for the app (a singleton), so the title bar of any page the web view loads shows the same, and
/// syncs run one at a time. A sync that fails leaves the last copy as it was, and says why: on the page showing, or, for
/// one that failed before any page listened (the start's), once one does (<see cref="TakeUnshownFailure"/>). The WPF
/// app's SyncViewModel, as a plain class.
/// </summary>
public sealed class SyncState : ObservableState
{
    public const string FailureContext = "Could not sync from TinapayanRMS";

    public const string OrdersFailureContext = "Could not take sales orders from TinapayanSMS";

    private readonly RmsSync _sync;
    private readonly SmsOrderImport _orders;
    private readonly IRecipeCopyRepository _recipes;
    private readonly TimeProvider _clock;
    private readonly ILogger _logger;
    private readonly Lock _gate = new();
    private string? _unshownFailure;

    public SyncState(RmsSync sync, SmsOrderImport orders, IRecipeCopyRepository recipes, TimeProvider clock, ILogger logger)
    {
        _sync = sync;
        _orders = orders;
        _recipes = recipes;
        _clock = clock;
        _logger = logger.ForContext<SyncState>();
        SyncCommand = new ScreenCommand(() => SyncAsync(announce: true), () => !IsSyncing);
    }

    /// <summary>
    /// After each sync, the screen's word on it: what an announced one copied, or why one failed, quiet or not. Raised on
    /// whichever thread the sync ran on.
    /// </summary>
    public event Action<SyncFinished>? Finished;

    private RecipeSync? _last;
    /// <summary>The last sync that went through, any PC's; null before the first.</summary>
    public RecipeSync? Last
    {
        get => _last;
        private set
        {
            if (RaiseAndSetIfChanged(ref _last, value))
            {
                RaisePropertyChanged(nameof(SyncedText));
            }
        }
    }

    private bool _isSyncing;
    public bool IsSyncing
    {
        get => _isSyncing;
        private set
        {
            if (RaiseAndSetIfChanged(ref _isSyncing, value))
            {
                RaisePropertyChanged(nameof(SyncedText));
                SyncCommand.Refresh();
            }
        }
    }

    /// <summary>"Synced today, 7:42 AM · 84 mixes", "Syncing from TinapayanRMS…", or "Never synced from TinapayanRMS".</summary>
    public string SyncedText => IsSyncing
        ? "Syncing from TinapayanRMS…"
        : Last is { } last
            ? string.Create(CultureInfo.CurrentCulture, $"Synced {WhenText(last.SyncedAt)} · {Count(last.MixCount, "mix", "mixes")}")
            : "Never synced from TinapayanRMS";

    /// <summary>The title bar's Sync: syncs, and says what it copied.</summary>
    public ScreenCommand SyncCommand { get; }

    /// <summary>Reads when the copy was last made, which another PC may have done since.</summary>
    public async Task LoadAsync()
    {
        try
        {
            Last = await _recipes.GetLastSyncAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            // The title bar keeps what it showed; the screens' own loads say the database can't be reached.
            _logger.Warning(ex, "Could not read when the copy of TinapayanRMS's recipes was made");
        }
    }

    /// <summary>Syncs, saying nothing unless it fails: at the start, every 30 minutes, and after Settings.</summary>
    public Task SyncQuietlyAsync() => SyncAsync(announce: false);

    /// <summary>
    /// The failure of a sync no page heard of, once: the start's, which runs before the window's page has drawn. Null when
    /// there's none.
    /// </summary>
    public string? TakeUnshownFailure()
    {
        lock (_gate)
        {
            var failure = _unshownFailure;
            _unshownFailure = null;
            return failure;
        }
    }

    private async Task SyncAsync(bool announce)
    {
        lock (_gate)
        {
            // One at a time: a sync asked for while one runs is the one running.
            if (IsSyncing)
            {
                return;
            }

            IsSyncing = true;
        }

        // The recipes, then TinapayanSMS's sales orders: each says on its own how it went, so one failing doesn't keep
        // the other from coming.
        var recipesTold = await SyncRecipesAsync(announce);
        var ordersTold = await ImportOrdersAsync(announce);
        IsSyncing = false;
        Tell(recipesTold);
        if (ordersTold is not null)
        {
            Tell(ordersTold);
        }
    }

    private async Task<SyncFinished> SyncRecipesAsync(bool announce)
    {
        RecipeSync synced;
        try
        {
            synced = await _sync.SyncAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            return new SyncFinished(Succeeded: false, $"{FailureContext}: {Logged(ex)}");
        }

        Last = synced;
        return new SyncFinished(
            Succeeded: true,
            announce
                ? $"Synced from TinapayanRMS: {Count(synced.MixCount, "mix", "mixes")}, {Count(synced.IngredientCount, "ingredient", "ingredients")} and {Count(synced.ProductCount, "product", "products")}."
                : null);
    }

    /// <summary>
    /// What taking SMS's sales orders comes to: null when there's nothing to say (the link is off, or a quiet sync took
    /// nothing new), what it took, or what needs a person.
    /// </summary>
    private async Task<SyncFinished?> ImportOrdersAsync(bool announce)
    {
        SmsImport imported;
        try
        {
            imported = await _orders.ImportAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            return new SyncFinished(Succeeded: false, $"{OrdersFailureContext}: {Logged(ex)}");
        }

        if (imported.NeedsAttention.Count > 0)
        {
            _logger.Warning("Sales orders from TinapayanSMS need review: {Orders}", imported.NeedsAttention);
            return new SyncFinished(Succeeded: false, $"Sales orders from TinapayanSMS need review: {string.Join(" ", imported.NeedsAttention)}");
        }

        return imported.ChangedAny && (announce || imported.Added > 0)
            ? new SyncFinished(
                Succeeded: true,
                string.Create(
                    CultureInfo.CurrentCulture,
                    $"From TinapayanSMS: {Count(imported.Added, "new sales order", "new sales orders")}, {imported.Updated:#,0} updated and {imported.Cancelled:#,0} cancelled."))
            : null;
    }

    private string Logged(Exception ex)
    {
        var failure = Failure.Of(ex);
        if (failure.IsRejection)
        {
            _logger.Warning(ex, "Refused: {Reason}", failure.Text);
        }
        else
        {
            _logger.Error(ex, "Failed: {Reason}", failure.Text);
        }

        return failure.Text;
    }

    private void Tell(SyncFinished finished)
    {
        var listeners = Finished;
        if (listeners is null && !finished.Succeeded)
        {
            lock (_gate)
            {
                _unshownFailure = finished.Message;
            }
        }

        listeners?.Invoke(finished);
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

/// <summary>How a sync ended: <paramref name="Message"/> is what the screen says, null for a quiet one that went through.</summary>
public sealed record SyncFinished(bool Succeeded, string? Message);
