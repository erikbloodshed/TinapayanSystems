using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanMMS.Presentation.Shared;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Stock;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Items;

/// <summary>
/// The Items view (docs/adr/0021): the items, in a list by category (<see cref="List"/>), beside a strip of tabs, each an
/// item's form of its own (<see cref="ItemForm"/>), so several can be open at once, each with its edits and its undo. An item
/// picked in the list opens in the preview tab, which the next pick replaces while it holds nothing unsaved; New and the
/// list's Copy start one there too. The view keeps what every form reads (the items and what they pick from) and the load
/// that brings them, which keeps each form, and what's typed into it, as it is. TinapayanRMS's RawMaterialsState.
/// </summary>
public sealed class ItemsState : RecordViewState<ItemForm>, IItemsListHost
{
    private readonly IItemQueries _queries;
    private readonly IItemEditor _editor;
    private readonly IStockQueries _stock;
    private readonly ICategoryEditor _categoryEditor;
    private readonly IUnitOfMeasureEditor _unitEditor;
    private readonly ILogger _logger;

    public ItemsState(IItemQueries queries, IItemEditor editor, ItemLookupEditors lookups, IStockQueries stock, IViewStateStore viewStateStore, ILogger logger)
        : base(logger)
    {
        ArgumentNullException.ThrowIfNull(lookups);
        _queries = queries;
        _editor = editor;
        _stock = stock;
        _categoryEditor = lookups.Categories;
        _unitEditor = lookups.Units;
        _logger = logger;
        List = new ItemsList(this, editor, viewStateStore);

        // Runs each time the page opens (ScreenBase), on every change elsewhere, and after the forms' own saves. It merges
        // rather than replaces, so each form keeps what's typed; it runs as the form showing does (Runner).
        LoadCommand = new ScreenCommand(() => Runner.RunLoadAsync(LoadAsync));
        NewCommand = ScreenCommand.Of(() => List.NewInList());

        // The view opens on a blank new item: the first one picked takes its place.
        Show(AddTab(isPreview: true));
        Form!.StartNew(null);
    }

    public ItemsList List { get; }

    public IReadOnlyList<ItemSummary> Items { get; private set; } = [];

    public ItemChoices Choices { get; private set; } = new([], [], [], [], ReceivingFields.Default);

    public IReadOnlyList<Choice> Categories => Choices.Categories;

    public override ScreenCommand LoadCommand { get; }

    public override ScreenCommand NewCommand { get; }

    protected override RecordList ViewList => List;

    protected override ItemForm NewForm() => new(this, _queries, _editor, _stock, _logger);

    private async Task LoadAsync()
    {
        var (choices, items) = await BothAsync(_queries.GetChoicesAsync(CancellationToken.None), _queries.ListAsync(CancellationToken.None));

        // A category deleted since (Settings → Categories, here or on another PC) is no longer one a form can hold.
        var gone = Choices.Categories.Select(c => c.Id).Except(choices.Categories.Select(c => c.Id)).ToList();
        var forms = Tabs.All.Select(tab => tab.Form).ToList();
        var loads = forms.Select(form => (Form: form, Load: form.BeginLoad())).ToList();
        RefreshingEach(forms, () =>
        {
            ApplyRefresh(() =>
            {
                Choices = choices;
                Items = items;
                RaisePropertyChanged(nameof(Items));
                RaisePropertyChanged(nameof(Choices));
                List.RefreshTree();
            });
            foreach (var (form, load) in loads)
            {
                form.TakeLoad(load);
            }

            foreach (var (form, categoryId) in forms.SelectMany(f => gone.Select(id => (Form: f, CategoryId: id))))
            {
                form.ForgetCategory(categoryId);
            }
        });
        foreach (var (form, load) in loads)
        {
            await form.EndLoadAsync(load);
        }

        OpenRecordWaiting();
    }

    private void OpenFromList(ItemSummary item, bool keep = false) => OpenInTab(item.Id, keep, form => form.Pick(item));

    /// <summary>IRecordOpener: the item in the view's address (Back, Forward, a link, Find), opened as a pick in the list does.</summary>
    public override void OpenRecord(int id)
    {
        RecordToOpen = null;
        if (Items.FirstOrDefault(i => i.Id == id) is not { } item)
        {
            RecordToOpen = id;
            return;
        }

        // One open already keeps the list as it's searched: going back to its tab isn't looking for it.
        if (!List.VisibleItems.Contains(item) && Tabs.Holding(id) is null)
        {
            List.SearchText = string.Empty;
        }

        OpenFromList(item);
    }

    public override bool OpenByName(string text)
    {
        if (RecordNameMatch.Best(Items, i => i.Name, text) is not { } item)
        {
            return false;
        }

        OpenRecord(item.Id);
        return true;
    }

    // The item picked, from the moment it's picked: the list syncs its row to it in the middle of the pick's own change.
    ItemSummary? IItemsListHost.SelectedItem => Form?.SelectedItem;

    int? IItemsListHost.EditingCategoryId => Form?.Category?.Id;

    /// <summary>
    /// Adds a category of that name (Settings' Edit right), as a form's Category picker offers to, and reads the view again,
    /// so it lists it: the category, or null if it isn't there after all.
    /// </summary>
    internal async Task<Choice?> AddCategoryAsync(string name)
    {
        await _categoryEditor.SaveAsync(new([new CategoryDetail(0, name)], [], []), CancellationToken.None);
        await LoadCommand.ExecuteAsync();
        return Categories.FirstOrDefault(c => string.Equals(c.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Adds a unit of that name and abbreviation (Settings' Edit right), as a form's unit pickers offer to, and reads the
    /// view again, so they list it: the unit, or null if it isn't there after all.
    /// </summary>
    internal async Task<UnitOfMeasureDetail?> AddUnitAsync(UnitOfMeasureDetail unit)
    {
        await _unitEditor.SaveAsync(new([unit with { Id = 0 }], [], []), CancellationToken.None);
        await LoadCommand.ExecuteAsync();
        return Choices.Units.FirstOrDefault(u => string.Equals(u.Name, unit.Name.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    void IItemsListHost.Pick(ItemSummary item) => OpenFromList(item);

    void IItemsListHost.KeepOpen(ItemSummary item) => OpenFromList(item, keep: true);

    void IItemsListHost.StartNew(int? categoryId) => OpenDraft(form => form.StartNew(categoryId));

    void IItemsListHost.StartCopyOf(ItemSummary item) => OpenDraft(form => form.StartCopyOf(item));

    void IItemsListHost.NameNew(string name) => Form?.NameNew(name);

    void IItemsListHost.ClearNewName() => Form?.ClearNewName();

    void IItemsListHost.Renamed(int id, string name) => Tabs.Holding(id)?.Form.TakeRename(name);

    void IItemsListHost.Moved(IReadOnlyList<ItemMove> moves)
    {
        foreach (var move in moves)
        {
            Tabs.Holding(move.ItemId)?.Form.TakeMove(move.CategoryId);
        }
    }

}

/// <summary>
/// The Settings tables an item's form adds to as it's typed in: the categories its Category picker offers (CategoryPicker)
/// and the units its unit pickers do (UnitPicker). One thing the view takes, as the view's own use cases are, so adding to
/// another table later doesn't widen its constructor (the repository's docs/adr/0002).
/// </summary>
public sealed record ItemLookupEditors(ICategoryEditor Categories, IUnitOfMeasureEditor Units);
