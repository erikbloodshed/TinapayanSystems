using Tinapayan.Shared.Presentation.Screens;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using ILogger = Serilog.ILogger;

namespace TinapayanBMS.Presentation.Settings;

/// <summary>A stock location on Settings → Stock, named and set aside in place.</summary>
public sealed class StockLocationRow(StockLocation location) : ObservableState
{
    public StockLocation Saved { get; } = location;

    public int Id => Saved.Id;

    public bool IsPreWeigh => Saved.Id == StockLocation.PreWeighId;

    public string StoreText => StockRules.StoreName(Saved.Store);

    private string _name = location.Name;

    public string Name
    {
        get => _name;
        set
        {
            if (RaiseAndSetIfChanged(ref _name, value ?? string.Empty))
            {
                RaisePropertyChanged(nameof(IsChanged));
            }
        }
    }

    private bool _isActive = location.IsActive;

    public bool IsActive
    {
        get => _isActive;
        set
        {
            if (RaiseAndSetIfChanged(ref _isActive, value))
            {
                RaisePropertyChanged(nameof(IsChanged));
            }
        }
    }

    public bool IsChanged => !string.Equals(Name.Trim(), Saved.Name, StringComparison.Ordinal) || IsActive != Saved.IsActive;
}

/// <summary>
/// Settings → Stock: where the raw materials are kept (SOP-PRD-001, section 1): the pre-weigh department, and primary
/// storage's locations, each with its own stock cards.
/// </summary>
public sealed class StockSettingsState : ScreenState
{
    private readonly IStockRepository _stock;

    public StockSettingsState(IStockRepository stock, ILogger logger)
        : base(logger)
    {
        _stock = stock;
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(LoadAsync));
        AddCommand = new ScreenCommand(() => RunSafelyAsync(AddAsync), () => NewName.Trim().Length > 0);
    }

    private IReadOnlyList<StockLocationRow> _locations = [];

    public IReadOnlyList<StockLocationRow> Locations
    {
        get => _locations;
        private set => RaiseAndSetIfChanged(ref _locations, value);
    }

    private string _newName = string.Empty;

    public string NewName
    {
        get => _newName;
        set
        {
            if (RaiseAndSetIfChanged(ref _newName, value ?? string.Empty))
            {
                AddCommand.Refresh();
            }
        }
    }

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand AddCommand { get; }

    public Task SaveAsync(StockLocationRow row) => RunSafelyAsync(async () =>
    {
        await _stock.SaveLocationAsync(
            new StockLocation { Id = row.Id, Name = row.Name, Store = row.Saved.Store, IsActive = row.IsActive, Version = row.Saved.Version },
            CancellationToken.None);
        await LoadAsync();
        SuccessMessage = $"{row.Name.Trim()} was saved.";
    });

    public Task DeleteAsync(StockLocationRow row) => RunWithConfirmationAsync(
        $"Delete the location {row.Saved.Name}?",
        async () =>
        {
            await _stock.DeleteLocationAsync(row.Id, CancellationToken.None);
            await LoadAsync();
        });

    private async Task LoadAsync() => Locations = [.. (await _stock.GetLocationsAsync(CancellationToken.None)).Select(l => new StockLocationRow(l))];

    private async Task AddAsync()
    {
        var name = NewName.Trim();
        await _stock.SaveLocationAsync(new StockLocation { Name = name }, CancellationToken.None);
        NewName = string.Empty;
        await LoadAsync();
        SuccessMessage = $"{name} was added to primary storage.";
    }
}
