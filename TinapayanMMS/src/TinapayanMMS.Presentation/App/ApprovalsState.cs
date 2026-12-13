using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.UseCases.Changes;
using TinapayanMMS.UseCases.Purchasing;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.App;

/// <summary>
/// What waits for the signed-in user's approval, as the title bar's badge counts it (docs/adr/0024): read as someone signs
/// in, and again whenever a form that waits for approval changes on any PC, or the line to MMS Server comes back.
/// </summary>
public sealed class ApprovalsState : ObservableState, IDisposable
{
    private static readonly ChangeArea[] Watched = [ChangeArea.PurchaseOrders, ChangeArea.Requisitions, ChangeArea.StockControl, ChangeArea.Users];

    private readonly IApprovalQueries _queries;
    private readonly IChangeNotices _notices;
    private readonly CurrentUserState _user;
    private readonly ILogger _logger;

    public ApprovalsState(IApprovalQueries queries, IChangeNotices notices, CurrentUserState user, ILogger logger)
    {
        _queries = queries;
        _notices = notices;
        _user = user;
        _logger = logger;
        _notices.Changed += OnChanged;
        _notices.Reconnected += OnReconnected;
        _user.Changed += OnUserChanged;
    }

    private ApprovalsWaiting _waiting = new(0);

    public ApprovalsWaiting Waiting { get => _waiting; private set => RaiseAndSetIfChanged(ref _waiting, value); }

    /// <summary>Reads again what waits; nothing while no one is signed in. A failure is logged, the count left as it was.</summary>
    public async Task RefreshAsync()
    {
        if (_user.User is null)
        {
            Waiting = new(0);
            return;
        }

        try
        {
            Waiting = await _queries.GetWaitingAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "The approvals waiting couldn't be read");
        }
    }

    private void OnChanged(ChangeArea area, long id)
    {
        if (Watched.Contains(area))
        {
            _ = RefreshAsync();
        }
    }

    private void OnReconnected() => _ = RefreshAsync();

    private void OnUserChanged() => _ = RefreshAsync();

    public void Dispose()
    {
        _notices.Changed -= OnChanged;
        _notices.Reconnected -= OnReconnected;
        _user.Changed -= OnUserChanged;
    }
}
