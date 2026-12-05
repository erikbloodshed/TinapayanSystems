using System.Collections.ObjectModel;
using System.Reactive.Disposables;
using System.Reactive.Subjects;
using DynamicData;
using DynamicData.Binding;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using ILogger = Serilog.ILogger;
using TinapayanRMS.Presentation.Shared;
using TinapayanRMS.Presentation.Trees;
using TinapayanRMS.UseCases.RawMaterials;

namespace TinapayanRMS.Presentation.RawMaterials;

/// <summary>
/// The Raw Materials view: ingredients and packaging in one list (<see cref="List"/>) beside a strip of tabs, each a
/// material's form of its own (<see cref="RawMaterialForm"/>, through <see cref="RecordViewState{TForm}.Tabs"/>), so several
/// can be open at once, each with its edits and its undo. A material picked in the list opens in the preview tab, which the
/// next pick replaces while it holds nothing unsaved; New and the list's Copy start one there too. The view keeps what
/// every form reads (the materials, the categories, the units of measure and Settings' cost buffer) and the load that
/// brings them, which keeps each form, and what's typed into it, as it is. It opens on a blank new material in the preview
/// tab, as the screen always has.
/// </summary>
public sealed class RawMaterialsState : RecordViewState<RawMaterialForm>, IRawMaterialsListHost
{
    private readonly IRawMaterialQueries _queries;
    private readonly IRawMaterialEditor _editor;
    private readonly IRawMaterialCategoryEditor _categoryEditor;
    private readonly ILogger _logger;
    private readonly ReadOnlyObservableCollection<RawMaterial> _rawMaterials;
    private readonly ReadOnlyObservableCollection<RawMaterial> _ingredients;
    private readonly ReadOnlyObservableCollection<RawMaterialCategory> _categories;

    // What the forms ask of other screens, passed on from whichever form asks (Wire).
    private readonly Subject<int> _productOpenRequests = new();
    private readonly Subject<int> _subRecipeOpenRequests = new();

    // What the list asks of another screen: a new made ingredient's recipe, written first on Sub-Recipes.
    private readonly Subject<int> _newMadeIngredientRequests = new();

    /// <param name="queries">What the view and its forms read.</param>
    /// <param name="editor">What the forms and the list save, delete, rename and move.</param>
    /// <param name="categoryEditor">What the list and the forms' Category pickers do to the categories.</param>
    /// <param name="supplierEditor">What the forms' Supplier cells add a supplier with.</param>
    public RawMaterialsState(
        IRawMaterialQueries queries,
        IRawMaterialEditor editor,
        IRawMaterialCategoryEditor categoryEditor,
        ISupplierEditor supplierEditor,
        IViewStateStore viewStateStore,
        ILogger logger)
        : base(logger)
    {
        _queries = queries;
        _editor = editor;
        _categoryEditor = categoryEditor;
        _logger = logger;
        Suppliers = new RawMaterialSuppliers(supplierEditor, this);

        // The lists the forms and the list read, bound first. The categories before the list's own subscriptions to them, so
        // its folders read them changed.
        var byName = SortExpressionComparer<RawMaterial>.Ascending(m => m.Name);
        CategoryCache.Connect()
            .SortAndBind(out _categories, SortExpressionComparer<RawMaterialCategory>.Ascending(c => c.Name))
            .Subscribe();
        RawMaterialCache.Connect()
            .SortAndBind(out _rawMaterials, byName)
            .Subscribe();
        RawMaterialCache.Connect()
            .Filter(m => m.Type == RawMaterialType.Ingredient)
            .SortAndBind(out _ingredients, byName)
            .Subscribe();

        List = new RawMaterialsList(this, RawMaterialCache, CategoryCache, editor, categoryEditor, viewStateStore);

        // Runs each time the page opens (ScreenBase) and after the forms' own saves. It merges rather than replaces, so each
        // form keeps its selection, picker choices and unsaved edits while picking up what changed elsewhere, such as a unit
        // renamed in Settings. It runs as the form showing does (Runner).
        LoadCommand = new ScreenCommand(() => Runner.RunLoadAsync(LoadAsync));

        // Through the list, which adds the new material's row for its name to be typed into (NewInList), and starts it
        // through the view (StartNew).
        NewCommand = ScreenCommand.Of(() => List.NewInList());

        // The view opens on a blank new material, as the screen always has: the first one picked takes its place.
        Show(AddTab(isPreview: true));
    }

    /// <summary>The list: the materials by type and category, searched, the rows picked, their menus, moves and naming in place.</summary>
    public RawMaterialsList List { get; }

    /// <summary>Every material, by id: what the list searches and moves, and the forms' own pickers follow.</summary>
    internal SourceCache<RawMaterial, int> RawMaterialCache { get; } = new(m => m.Id);

    /// <summary>Every category, by id: the list's folders, and what the forms' Category pickers follow.</summary>
    internal SourceCache<RawMaterialCategory, int> CategoryCache { get; } = new(c => c.Id);

    /// <summary>Every raw material, by name.</summary>
    public ReadOnlyObservableCollection<RawMaterial> RawMaterials => _rawMaterials;

    /// <summary>The ingredients only, by name: packaging never goes in a recipe.</summary>
    public ReadOnlyObservableCollection<RawMaterial> Ingredients => _ingredients;

    /// <summary>Every category, by name.</summary>
    public ReadOnlyObservableCollection<RawMaterialCategory> Categories => _categories;

    /// <summary>Every unit of measure, by name, for the forms' base unit and pack pickers and the standard units they offer.</summary>
    public ObservableCollection<UnitOfMeasure> UnitsOfMeasure { get; } = [];

    /// <summary>
    /// The sub-recipes a made ingredient can be made from, for every form's Made from picker: the Sub-Recipes screen's
    /// recipes, packaging sets left out. The view's, so a form made after the last load lists them too.
    /// </summary>
    public ObservableCollection<SubRecipe> SubRecipeOptions { get; } = [];

    /// <summary>The suppliers every form's prices pick from (Settings → Suppliers), as of the last load or a Supplier cell's add.</summary>
    public RawMaterialSuppliers Suppliers { get; }

    /// <summary>The kits, in their order, which a made ingredient's add-ins' Kit column offers (Settings → Kits), as of the last load.</summary>
    public ObservableCollection<Kit> Kits { get; } = [];

    /// <summary>What a new material's Cost Buffer % starts at (Settings → Costing Defaults), as of the last load.</summary>
    internal decimal DefaultCostBufferPercent { get; private set; } = CostingDefaults.DefaultCostBufferPercent;

    private bool _showAllergens;
    /// <summary>
    /// Whether the forms show an ingredient's Allergens (Settings → Optional Fields), as of the last load: off until it's
    /// ticked. Hidden, what's saved stays in the draft and is saved again as it is.
    /// </summary>
    public bool ShowAllergens
    {
        get => _showAllergens;
        private set => RaiseAndSetIfChanged(ref _showAllergens, value);
    }

    private bool _showTolerance;
    /// <summary>Whether the forms show an ingredient's Tolerance %, as <see cref="ShowAllergens"/>.</summary>
    public bool ShowTolerance
    {
        get => _showTolerance;
        private set => RaiseAndSetIfChanged(ref _showTolerance, value);
    }

    /// <summary>Reads the materials, categories, units of measure and Settings' cost buffer again, and merges them into the list and every open form.</summary>
    public override ScreenCommand LoadCommand { get; }

    /// <summary>
    /// New, from a form's header, the list or the Vim keys' <c>:new</c>: a blank new material in the preview tab, so a tab
    /// holding changes is left as it is, and one holding none is used for it.
    /// </summary>
    public override ScreenCommand NewCommand { get; }

    /// <summary>The products a form's Dependents tile asks to open, by id. ScreenLinks opens each on Products.</summary>
    public IObservable<int> ProductOpenRequests => _productOpenRequests;

    /// <summary>The sub-recipes a made ingredient's Made from asks to open, by id. ScreenLinks opens each on Sub-Recipes.</summary>
    public IObservable<int> SubRecipeOpenRequests => _subRecipeOpenRequests;

    /// <summary>
    /// The list's New Made Ingredient, by the Made category it's for: ScreenLinks starts a new sub-recipe for its recipe on
    /// Sub-Recipes, whose Save then asks for the made ingredient in that category.
    /// </summary>
    public IObservable<int> NewMadeIngredientRequests => _newMadeIngredientRequests;

    protected override RecordList ViewList => List;

    protected override RawMaterialForm NewForm() => new(this, _queries, _editor, _categoryEditor, _logger);

    protected override IDisposable Wire(RawMaterialForm form) => new CompositeDisposable(
        form.Dependents.ProductOpenRequests.Subscribe(_productOpenRequests.OnNext),
        form.Recipe.SubRecipeOpenRequests.Subscribe(_subRecipeOpenRequests.OnNext));

    /// <summary>The materials, categories, units of measure and cost buffer read again and merged, every form and its selection kept.</summary>
    private async Task LoadAsync()
    {
        // Off the UI thread, as Products reads its lists: on it, each read came back to it before the next began, and waited its
        // turn behind whatever the screen was drawing. The reads are one moment (ReadCatalogAsync). The products using each
        // form's material are read with them, since Products may have started or stopped using one meanwhile.
        int[] dependentsFor = [.. Tabs.All.Select(tab => tab.Form.DetailMaterialId).OfType<int>()];

        // What each form's Dependents tiles were as the load set out: a form showing others by the time the load reaches it
        // (another material picked, or this one read again) keeps its own, newer than the load's read.
        var tilesAtStart = Tabs.All.ToDictionary(tab => tab.Form, tab => tab.Form.Dependents.Shown);
        var catalog = await Task.Run(() => _queries.ReadCatalogAsync(dependentsFor, CancellationToken.None));

        // What each form shows, by id, before anything it reads is replaced.
        var forms = Tabs.All.Select(tab => tab.Form).ToList();
        var loads = forms.Select(form => (Form: form, Load: form.BeginLoad())).ToList();

        // Within every form's refresh at once, so nothing the merge writes, into the lists or the forms, is taken for an edit.
        RefreshingEach(forms, () =>
        {
            ApplyRefresh(() => Merge(catalog));

            foreach (var (form, load) in loads)
            {
                form.TakeLoad(load, catalog.CostingDefaults.CostBufferPercent);
            }
        });

        foreach (var (form, load) in loads)
        {
            await form.EndLoadAsync(load, materialId =>
                tilesAtStart.TryGetValue(form, out var shown) && shown == form.Dependents.Shown ? catalog.Dependents.GetValueOrDefault(materialId) : null);
        }

        OpenRecordWaiting();
    }

    /// <summary>The view's lists and Settings' figures as <paramref name="catalog"/> read them, each row unchanged kept as it was.</summary>
    private void Merge(RawMaterialsCatalog catalog)
    {
        CategoryCache.MergeFrom(catalog.Categories);
        UnitsOfMeasure.MergeFrom([.. catalog.UnitsOfMeasure.OrderBy(u => u.Name)], u => u.Id);

        // A packaging set is never a recipe to make an ingredient from.
        SubRecipeOptions.MergeFrom([.. catalog.SubRecipes.Where(s => s.Role is not { IsPackaging: true })], s => s.Id);
        RawMaterialCache.MergeFrom(catalog.RawMaterials);
        Suppliers.Show(catalog.Suppliers);
        Kits.MergeFrom(catalog.Kits, k => k.Id);
        DefaultCostBufferPercent = catalog.CostingDefaults.CostBufferPercent;
        ShowAllergens = catalog.CostingDefaults.ShowAllergens;
        ShowTolerance = catalog.CostingDefaults.ShowTolerance;
    }

    /// <summary>A form's own Save read its material back: the list takes the fresh copy at once.</summary>
    internal void TakeSaved(RawMaterial saved) => RawMaterialCache.AddOrUpdate(saved);

    /// <summary>A material picked in the list: its tab, or the preview tab.</summary>
    private void OpenFromList(RawMaterial material, bool keep = false) => OpenInTab(material.Id, keep, form => form.Pick(material));

    /// <summary>
    /// IRecordOpener: the material in the view's address (Back, Forward, a link from another screen, Find), shown as a pick in
    /// the list shows it, a search hiding its row cleared. A list that doesn't hold it yet opens it at the end of the next
    /// load, which showing the view runs.
    /// </summary>
    public override void OpenRecord(int id)
    {
        RecordToOpen = null;
        if (RawMaterials.FirstOrDefault(m => m.Id == id) is not { } material)
        {
            RecordToOpen = id;
            return;
        }

        if (!List.VisibleRawMaterials.Contains(material))
        {
            List.SearchText = string.Empty;
        }

        OpenFromList(material);
    }

    /// <summary>The Vim command line's <c>:e name</c>: opens the material the name means best, as an address would.</summary>
    public override bool OpenByName(string text)
    {
        if (RecordNameMatch.Best(RawMaterials, material => material.Name, text) is not { } material)
        {
            return false;
        }

        OpenRecord(material.Id);
        return true;
    }

    /// <summary>
    /// Deletes <paramref name="material"/> once it's confirmed: a form's Delete, for its own, or the list's, for any, asked as
    /// <paramref name="asker"/>'s question (the view's own with none). The tab holding it closes, as it's gone.
    /// </summary>
    internal Task DeleteAsync(RawMaterial material, RawMaterialForm? asker) =>
        DeleteRecordAsync(
            material.Id,
            asker,
            $"Delete '{material.Name}'? This can't be undone.",
            () => _editor.DeleteAsync(material.Id, CancellationToken.None));

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            // A change still settling when the app closes is written now, rather than lost.
            List.Dispose();
        }

        base.Dispose(disposing);

        if (disposing)
        {
            RawMaterialCache.Dispose();
            CategoryCache.Dispose();
            _productOpenRequests.Dispose();
            _subRecipeOpenRequests.Dispose();
            _newMadeIngredientRequests.Dispose();
        }
    }

    // What the list asks of the view (IRawMaterialsListHost) on top of what any record view's list asks (RecordViewState):
    // the form showing, and what the list's actions do to the forms holding the materials they act on.
    RawMaterial? IRawMaterialsListHost.SelectedRawMaterial => Form?.SelectedRawMaterial;

    RawMaterialCategory? IRawMaterialsListHost.EditingCategory => Form?.EditingCategory;

    Task IRawMaterialsListHost.LoadAsync() => LoadCommand.ExecuteAsync();

    void IRawMaterialsListHost.Pick(RawMaterial material) => OpenFromList(material);

    void IRawMaterialsListHost.KeepOpen(RawMaterial material) => OpenFromList(material, keep: true);

    void IRawMaterialsListHost.StartNew(RawMaterialType type, int? categoryId, RawMaterialSource source) =>
        OpenDraft(form => form.StartNew(type, categoryId, source));

    void IRawMaterialsListHost.StartMadeIngredientFromRecipe(int categoryId) => _newMadeIngredientRequests.OnNext(categoryId);

    void IRawMaterialsListHost.StartCopyOf(RawMaterial material) => OpenDraft(form => form.StartCopyOf(material));

    Task IRawMaterialsListHost.DeleteAsync(RawMaterial material) => DeleteAsync(material, Form);

    void IRawMaterialsListHost.NameNew(string name) => Form?.NameNew(name);

    void IRawMaterialsListHost.ClearNewName() => Form?.ClearNewName();

    void IRawMaterialsListHost.Renamed(int id, string name) => Tabs.Holding(id)?.Form.TakeRename(name);

    void IRawMaterialsListHost.Moved(IReadOnlyList<RawMaterialMove> moves)
    {
        foreach (var move in moves)
        {
            Tabs.Holding(move.RawMaterialId)?.Form.TakeMove(move.CategoryId);
        }
    }

    void IRawMaterialsListHost.CategoryDeleted(int categoryId)
    {
        foreach (var tab in Tabs.All)
        {
            tab.Form.ForgetCategory(categoryId);
        }
    }
}
