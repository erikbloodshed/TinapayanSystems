using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Presentation.Shared;
using ILogger = Serilog.ILogger;

namespace TinapayanBMS.Presentation.StandingOrders;

/// <summary>
/// The Standing Orders view: the stores' regular replenishment orders (<see cref="List"/>) beside a strip of tabs, each a
/// standing order's form (<see cref="StandingOrderForm"/>), and Generate, which makes the Order Register's received orders
/// from them for a range of days, once a day however often it's run (TinapayanSOC's Generate Orders).
/// </summary>
public sealed class StandingOrdersState : RecordViewState<StandingOrderForm>, IStandingOrdersListHost
{
    private readonly IStandingOrderRepository _standings;
    private readonly IStoreRepository _stores;
    private readonly IRecipeCopyRepository _recipes;
    private readonly TimeProvider _clock;
    private readonly ILogger _logger;

    public StandingOrdersState(IStandingOrderRepository standings, IStoreRepository stores, IRecipeCopyRepository recipes, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _standings = standings;
        _stores = stores;
        _recipes = recipes;
        _clock = clock;
        _logger = logger;
        List = new StandingOrdersList(this);
        LoadCommand = new ScreenCommand(() => Runner.RunLoadAsync(LoadAsync));
        NewCommand = ScreenCommand.Of(() => OpenDraft(form => form.StartNew()));
        _generateFrom = Today.AddDays(1);
        _generateTo = Today.AddDays(7);
        GenerateCommand = new ScreenCommand(() => RunSafelyAsync(GenerateAsync), () => List.Rows.Any(s => s.IsActive));
    }

    public StandingOrdersList List { get; }

    public override ScreenCommand LoadCommand { get; }

    public override ScreenCommand NewCommand { get; }

    /// <summary>Generate: a received order for each day from <see cref="GenerateFrom"/> to <see cref="GenerateTo"/> an active standing order is for.</summary>
    public ScreenCommand GenerateCommand { get; }

    private DateOnly _generateFrom;

    public DateOnly GenerateFrom
    {
        get => _generateFrom;
        set => RaiseAndSetIfChanged(ref _generateFrom, value);
    }

    private DateOnly _generateTo;

    public DateOnly GenerateTo
    {
        get => _generateTo;
        set => RaiseAndSetIfChanged(ref _generateTo, value);
    }

    private IReadOnlyList<Store> _storeRows = [];

    public IReadOnlyList<Store> Stores
    {
        get => _storeRows;
        private set => RaiseAndSetIfChanged(ref _storeRows, value);
    }

    private IReadOnlyList<RmsProduct> _products = [];

    /// <summary>The current product list: the copy's production-stage products, by name.</summary>
    public IReadOnlyList<RmsProduct> Products
    {
        get => _products;
        private set => RaiseAndSetIfChanged(ref _products, value);
    }

    internal DateOnly Today => DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);

    internal int? DefaultStoreId => Stores.FirstOrDefault(s => s.IsActive)?.Id;

    protected override RecordList ViewList => List;

    protected override StandingOrderForm NewForm() => new(this, _standings, _logger);

    private async Task LoadAsync()
    {
        var standings = await _standings.GetAllAsync(CancellationToken.None);
        var stores = await _stores.GetAllAsync(CancellationToken.None);
        var products = await _recipes.GetProductsAsync(CancellationToken.None);
        var forms = Tabs.All.Select(tab => tab.Form).ToList();
        var loads = forms.Select(form => (Form: form, Load: form.BeginLoad())).ToList();
        RefreshingEach(forms, () =>
        {
            ApplyRefresh(() =>
            {
                Stores = stores;
                Products = [.. products.Where(p => p.Stage == RmsStages.Production).OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];
                List.TakeRows(standings);
            });
            foreach (var (form, load) in loads)
            {
                form.TakeLoad(load);
            }
        });
        foreach (var (form, load) in loads)
        {
            form.EndLoad(load);
        }

        GenerateCommand.Refresh();
        OpenRecordWaiting();
    }

    private async Task GenerateAsync()
    {
        StandingOrderRules.EnsureValidRange(GenerateFrom, GenerateTo);
        var now = _clock.GetLocalNow().DateTime;
        var made = await _standings.GenerateAsync(GenerateFrom, GenerateTo, new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, DateTimeKind.Unspecified), CancellationToken.None);
        SuccessMessage = made switch
        {
            0 => "There was nothing to make: every day in the range has its orders already.",
            1 => "1 order was made. It's on the Orders screen, to be checked and accepted.",
            _ => $"{made} orders were made. They're on the Orders screen, to be checked and accepted.",
        };
    }

    private void OpenFromList(StandingOrder standing, bool keep = false) => OpenInTab(standing.Id, keep, form => form.Pick(standing));

    public override void OpenRecord(int id)
    {
        RecordToOpen = null;
        if (List.Rows.FirstOrDefault(s => s.Id == id) is not { } standing)
        {
            RecordToOpen = id;
            return;
        }

        OpenFromList(standing);
    }

    public override bool OpenByName(string text)
    {
        if (RecordNameMatch.Best(List.Rows, s => s.Name, text) is not { } standing)
        {
            return false;
        }

        OpenRecord(standing.Id);
        return true;
    }

    /// <summary>Deletes a standing order once it's confirmed; the orders it made stay in the register.</summary>
    internal Task DeleteAsync(StandingOrder standing, StandingOrderForm? asker) =>
        DeleteRecordAsync(
            standing.Id,
            asker,
            $"Delete the standing order {standing.Name}? The orders it made stay in the register.",
            () => _standings.DeleteAsync(standing.Id, CancellationToken.None));

    StandingOrder? IStandingOrdersListHost.SelectedRow => Form?.SelectedRow;

    void IStandingOrdersListHost.Pick(StandingOrder standing) => OpenFromList(standing);

    void IStandingOrdersListHost.KeepOpen(StandingOrder standing) => OpenFromList(standing, keep: true);

    void IStandingOrdersListHost.StartNew() => OpenDraft(form => form.StartNew());

    Task IStandingOrdersListHost.DeleteAsync(StandingOrder standing) => DeleteAsync(standing, Form);
}
