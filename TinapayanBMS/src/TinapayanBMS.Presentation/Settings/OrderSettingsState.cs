using Tinapayan.Shared.Presentation.Screens;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.Domain.Entities;
using ILogger = Serilog.ILogger;

namespace TinapayanBMS.Presentation.Settings;

/// <summary>A store as Settings → Orders lists it: its name and whether it's offered, as typed, and as saved.</summary>
public sealed class StoreRow(Store store) : ObservableState
{
    public Store Saved { get; private set; } = store;

    public int Id => Saved.Id;

    private string _name = store.Name;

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

    private bool _isActive = store.IsActive;

    /// <summary>Offered for new orders; an inactive store keeps the orders it has.</summary>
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

    /// <summary>Something typed or ticked that isn't saved.</summary>
    public bool IsChanged => !string.Equals(Name.Trim(), Saved.Name, StringComparison.Ordinal) || IsActive != Saved.IsActive;
}

/// <summary>
/// Settings' Orders tab: the stores whose orders reach Production through the Main Store, and the cut-off time after which
/// an order received the day before its date goes into the next production cycle (SOP-PRD-001, step 1). Kept in the
/// database, for every PC. A store is saved on its own row; one with orders can't be deleted, only made inactive.
/// </summary>
public sealed class OrderSettingsState : ScreenState
{
    private readonly IStoreRepository _stores;
    private readonly IOrderSettingsRepository _settings;

    public OrderSettingsState(IStoreRepository stores, IOrderSettingsRepository settings, ILogger logger)
        : base(logger)
    {
        _stores = stores;
        _settings = settings;
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(LoadAsync));
        AddStoreCommand = new ScreenCommand(() => RunSafelyAsync(AddStoreAsync), () => NewStoreName.Trim().Length > 0);
        SaveCutOffCommand = new ScreenCommand(() => RunSafelyAsync(SaveCutOffAsync));
    }

    private IReadOnlyList<StoreRow> _storeRows = [];

    /// <summary>Every store, by name.</summary>
    public IReadOnlyList<StoreRow> Stores
    {
        get => _storeRows;
        private set => RaiseAndSetIfChanged(ref _storeRows, value);
    }

    private string _newStoreName = string.Empty;

    /// <summary>The name typed for a store to add.</summary>
    public string NewStoreName
    {
        get => _newStoreName;
        set
        {
            if (RaiseAndSetIfChanged(ref _newStoreName, value ?? string.Empty))
            {
                AddStoreCommand.Refresh();
            }
        }
    }

    private TimeOnly? _cutOffTime;

    /// <summary>The cut-off; empty for none.</summary>
    public TimeOnly? CutOffTime
    {
        get => _cutOffTime;
        set => RaiseAndSetIfChanged(ref _cutOffTime, value);
    }

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand AddStoreCommand { get; }

    public ScreenCommand SaveCutOffCommand { get; }

    /// <summary>Saves one store's name and Active, refused over a save made since it was read.</summary>
    public Task SaveStoreAsync(StoreRow row) => RunSafelyAsync(async () =>
    {
        await _stores.SaveAsync(new Store { Id = row.Id, Name = row.Name, IsActive = row.IsActive, Version = row.Saved.Version }, CancellationToken.None);
        await LoadAsync();
        SuccessMessage = $"{row.Name.Trim()} was saved.";
    });

    /// <summary>Deletes a store once it's confirmed; refused while it has orders.</summary>
    public Task DeleteStoreAsync(StoreRow row) => RunWithConfirmationAsync(
        $"Delete the store {row.Saved.Name}?",
        async () =>
        {
            await _stores.DeleteAsync(row.Id, CancellationToken.None);
            await LoadAsync();
        });

    private async Task LoadAsync()
    {
        var stores = await _stores.GetAllAsync(CancellationToken.None);
        var settings = await _settings.GetAsync(CancellationToken.None);
        Stores = [.. stores.Select(s => new StoreRow(s))];
        CutOffTime = settings.CutOffTime;
    }

    private async Task AddStoreAsync()
    {
        var name = NewStoreName.Trim();
        await _stores.SaveAsync(new Store { Name = name }, CancellationToken.None);
        NewStoreName = string.Empty;
        await LoadAsync();
        SuccessMessage = $"{name} was added.";
    }

    private async Task SaveCutOffAsync()
    {
        await _settings.SetAsync(new OrderSettings { CutOffTime = CutOffTime }, CancellationToken.None);
        SuccessMessage = CutOffTime is null ? "There's no cut-off now." : "The cut-off was saved.";
    }
}
