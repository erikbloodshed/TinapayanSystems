using System.Collections.Immutable;
using System.Globalization;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Presentation.Shared;
using ILogger = Serilog.ILogger;

namespace TinapayanBMS.Presentation.Batches;

/// <summary>A saved batch's form as it stands: what an undo step puts back, and what Save compares (its products as a set).</summary>
public sealed record SavedBatchFormSnapshot(int EditingId, string Name, int? RecipeId, decimal Multiplier, ImmutableArray<int> Members)
    : IFormSnapshot<SavedBatchFormSnapshot>
{
    public bool ShowsSameAs(SavedBatchFormSnapshot other) => this with { Members = [] } == other with { Members = [] } && Members.SequenceEqual(other.Members);
}

/// <summary>
/// A product that can share a saved batch, as its form offers it: one using the mix, ticked or not, or held by another
/// saved batch of the mix (<see cref="HeldBy"/>, not to be ticked here); or one ticked that no longer uses the mix
/// (<see cref="IsStale"/>), which a Save refuses until it's unticked.
/// </summary>
public sealed record MemberChoice(int ProductId, string Product, bool IsTicked, string? HeldBy, bool IsStale)
{
    /// <summary>"in Sweet Dough for the rolls", "no longer uses it", or nothing.</summary>
    public string Note => IsStale ? "no longer uses it" : HeldBy is { } other ? $"in {other}" : string.Empty;

    public bool CanTick => IsTicked || (HeldBy is null && !IsStale);
}

/// <summary>A product's share on the screen: "Ube Roll: per 1,000 g of Sweet Dough taken", over what it adds and their kits.</summary>
public sealed record ShareSection(string Title, IReadOnlyList<KitLine> Lines);

/// <summary>
/// One tab of the Saved tab: a batch saved under a name, one mix mixed at a multiple of itself (its multiplier), and the
/// products that share it; laid out for as many batches as typed (never saved) in the mix's kits, then each product's
/// share, what it puts on top per one batch of the mix. A new batch's mix is picked, which unticks what was ticked; a saved
/// one's is fixed. A Save is refused over a save made since the form opened it (its xmin), and while a product ticked no
/// longer uses the mix.
/// </summary>
public sealed class SavedBatchForm : RecordScreenState<SavedBatchFormSnapshot>, IDisposable, IRecordScreen, ITabForm
{
    public const string NewTitle = "New saved batch";

    private readonly SavedBatchesState _view;
    private readonly ISavedBatchRepository _batches;

    /// <summary>The products ticked, by id, and the names a stale one is said by: the saved batch's, then the recipe's.</summary>
    private ImmutableSortedSet<int> _members = [];
    private Dictionary<int, string> _savedNames = [];
    private SavedBatchLayout? _layout;

    internal SavedBatchForm(SavedBatchesState view, ISavedBatchRepository batches, ILogger logger)
        : base(logger)
    {
        _view = view;
        _batches = batches;
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is not (nameof(HasUnsavedChanges) or nameof(TabTitle) or nameof(RecordId)))
            {
                History.RefreshDirty();
            }
        };
        History.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(History.IsDirty))
            {
                RaisePropertyChanged(nameof(HasUnsavedChanges));
            }
        };
        SaveCommand = new ScreenCommand(() => RunSaveAsync(SaveAsync), () => History.IsDirty);
        DeleteCommand = new ScreenCommand(() => _view.DeleteAsync(SelectedRow!, this), () => SelectedRow is not null);
        PrintCommand = new ScreenCommand(() => RunSafelyAsync(() => _view.Print(Sheet())), () => _layout is { Kits.Kits.Count: > 0 });
        ClearForm();
    }

    public SavedBatchesState View => _view;

    private int _editingId;

    public int EditingId
    {
        get => _editingId;
        private set
        {
            if (RaiseAndSetIfChanged(ref _editingId, value))
            {
                RaisePropertyChanged(nameof(RecordId));
                RaisePropertyChanged(nameof(CanPickRecipe));
            }
        }
    }

    public int RecordId => SelectedRow?.Id ?? EditingId;

    public string TabTitle => HeaderTitle;

    private SavedBatch? _selectedRow;

    public SavedBatch? SelectedRow
    {
        get => _selectedRow;
        private set
        {
            if (RaiseAndSetIfChanged(ref _selectedRow, value))
            {
                RaisePropertyChanged(nameof(RecordId));
                _view.FormShowsAnother(this, value is not null);
            }
        }
    }

    private string _headerTitle = NewTitle;

    public string HeaderTitle
    {
        get => _headerTitle;
        private set
        {
            if (RaiseAndSetIfChanged(ref _headerTitle, value))
            {
                RaisePropertyChanged(nameof(TabTitle));
            }
        }
    }

    private string _name = string.Empty;

    public string Name
    {
        get => _name;
        set => RaiseAndSetIfChanged(ref _name, value ?? string.Empty);
    }

    private int? _recipeId;

    /// <summary>The mix the batch is made of, by RMS's id: picked for a new batch (<see cref="PickRecipe"/>), fixed once saved.</summary>
    public int? RecipeId
    {
        get => _recipeId;
        private set
        {
            if (RaiseAndSetIfChanged(ref _recipeId, value))
            {
                LayOut();
            }
        }
    }

    /// <summary>A new batch's mix is picked; a saved one's is the one it was made with.</summary>
    public bool CanPickRecipe => EditingId == 0;

    /// <summary>The mix as the copy has it, with its products; null before one's picked, or once no product uses it.</summary>
    public BatchRecipe? Recipe => RecipeId is { } id ? _view.Recipes.FirstOrDefault(r => r.SubAssemblyId == id) : null;

    /// <summary>The mix's name: the copy's, else as the batch was last saved.</summary>
    public string MixName => Recipe?.Name ?? SelectedRow?.MixName ?? string.Empty;

    private decimal _multiplier = 1m;

    /// <summary>How many of the mix's batches one of it is.</summary>
    public decimal Multiplier
    {
        get => _multiplier;
        set
        {
            if (RaiseAndSetIfChanged(ref _multiplier, value))
            {
                LayOut();
            }
        }
    }

    private decimal _batchCount = 1m;

    /// <summary>How many of it the layout and the kit sheet are for: whole ones, or a half on top. Never saved.</summary>
    public decimal BatchCount
    {
        get => _batchCount;
        set
        {
            if (RaiseAndSetIfChanged(ref _batchCount, value))
            {
                LayOut();
            }
        }
    }

    private IReadOnlyList<MemberChoice> _memberChoices = [];

    /// <summary>The products using the mix, ticked or not, then any ticked that no longer use it.</summary>
    public IReadOnlyList<MemberChoice> MemberChoices
    {
        get => _memberChoices;
        private set => RaiseAndSetIfChanged(ref _memberChoices, value);
    }

    private IReadOnlyList<KitSection> _kits = [];

    /// <summary>The mix's kits for the multiplier and the batches.</summary>
    public IReadOnlyList<KitSection> Kits
    {
        get => _kits;
        private set => RaiseAndSetIfChanged(ref _kits, value);
    }

    private IReadOnlyList<ShareSection> _shares = [];

    /// <summary>Each product ticked that puts something on top, with what it adds.</summary>
    public IReadOnlyList<ShareSection> Shares
    {
        get => _shares;
        private set => RaiseAndSetIfChanged(ref _shares, value);
    }

    private string _caption = string.Empty;

    /// <summary>"Dough · 2,000 g for 1 batch · Plain Roll takes it as it is".</summary>
    public string Caption
    {
        get => _caption;
        private set => RaiseAndSetIfChanged(ref _caption, value);
    }

    private string? _layoutNote;

    /// <summary>What's wrong with the layout: no mix, batches that can't be weighed, a product stale, a line over-split.</summary>
    public string? LayoutNote
    {
        get => _layoutNote;
        private set => RaiseAndSetIfChanged(ref _layoutNote, value);
    }

    public ScreenCommand LoadCommand => _view.LoadCommand;

    public ScreenCommand NewCommand => _view.NewCommand;

    public ScreenCommand SaveCommand { get; }

    public ScreenCommand DeleteCommand { get; }

    /// <summary>Print Kit Sheet: the kits and the shares, for the batches typed.</summary>
    public ScreenCommand PrintCommand { get; }

    /// <summary>
    /// A new batch's mix picked: one undo step, which unticks what was ticked (another mix's products), and names the batch
    /// for the mix while it has no name of its own.
    /// </summary>
    public void PickRecipe(BatchRecipe? recipe)
    {
        if (!CanPickRecipe || recipe?.SubAssemblyId == RecipeId)
        {
            return;
        }

        AsUndoStep(() =>
        {
            if (Name.Trim().Length == 0 || Name == Recipe?.Name)
            {
                Name = recipe?.Name ?? string.Empty;
            }

            SetMembers([]);
            RecipeId = recipe?.SubAssemblyId;
        });
    }

    /// <summary>A product's box ticked or cleared: one undo step. One another batch holds, or a stale one, can only be cleared.</summary>
    public void Tick(MemberChoice choice, bool on)
    {
        if (on == _members.Contains(choice.ProductId) || (on && !choice.CanTick))
        {
            return;
        }

        AsUndoStep(() => SetMembers(on ? _members.Add(choice.ProductId) : _members.Remove(choice.ProductId)));
    }

    public void Pick(SavedBatch? batch)
    {
        if (batch?.Id != SelectedRow?.Id || batch is null)
        {
            SelectedRow = batch;
            LoadIntoForm(batch);
        }
    }

    internal void StartNew()
    {
        ForgetRecordToOpen();
        ClearForm();
    }

    internal sealed class Load
    {
        public int? SelectedId { get; init; }

        public bool SavedSince { get; set; }
    }

    internal Load BeginLoad() => new() { SelectedId = SelectedRow?.Id };

    internal void TakeLoad(Load load)
    {
        SelectedRow = _view.List.Rows.FirstOrDefault(b => b.Id == load.SelectedId);
        load.SavedSince = FollowSavedVersion(SelectedRow is { } showing && showing.Id == EditingId ? showing.Version : SavedVersion);
    }

    /// <summary>The view's load is merged: a batch saved since, with nothing typed, is read in again; else laid out afresh over what a sync or a division changed.</summary>
    internal void EndLoad(Load load)
    {
        if (load.SavedSince && SelectedRow is { } savedAgain)
        {
            LoadIntoForm(savedAgain);
        }
        else
        {
            LayOut();
        }

        OpenRecordAskedFor();
    }

    private void SetMembers(ImmutableSortedSet<int> members)
    {
        _members = members;
        LayOut();
    }

    private async Task SaveAsync()
    {
        if (RecipeId is not { } recipeId)
        {
            throw new BusinessRuleException("Pick the mix the batch is made of.");
        }

        SavedBatchRules.EnsureNoneStale(StaleNames(), MixName);
        var batch = new SavedBatch
        {
            Id = EditingId,
            Name = Name,
            RmsSubAssemblyId = recipeId,
            MixName = MixName,
            Multiplier = Multiplier,
            Members = [.. _members.Select(id => new SavedBatchMember { RmsSubAssemblyId = recipeId, RmsProductId = id, ProductName = NameOf(id) })],
            Version = SavedVersionToSend ?? 0,
        };
        var id = await _batches.SaveAsync(batch, CancellationToken.None);
        await LoadCommand.ExecuteAsync();
        var saved = _view.List.Rows.FirstOrDefault(b => b.Id == id);
        SelectedRow = saved;
        LoadIntoForm(saved);
        SuccessMessage = $"{batch.Name.Trim()} was saved.";
    }

    private void ClearForm()
    {
        History.Clear();
        SelectedRow = null;
        FormVersion++;
        EditingId = 0;
        SavedVersion = null;
        HeaderTitle = NewTitle;
        _savedNames = [];
        Fill(string.Empty, null, 1m, []);
        History.MarkClean();
    }

    private void LoadIntoForm(SavedBatch? batch)
    {
        if (batch is null)
        {
            ClearForm();
            return;
        }

        History.Clear();
        if (batch.Id != EditingId)
        {
            FormVersion++;
        }

        EditingId = batch.Id;
        SavedVersion = batch.Version;
        HeaderTitle = batch.Name;
        _savedNames = batch.Members.ToDictionary(m => m.RmsProductId, m => m.ProductName);
        Fill(batch.Name, batch.RmsSubAssemblyId, batch.Multiplier, batch.Members.Select(m => m.RmsProductId));
        History.MarkClean();
    }

    private void Fill(string name, int? recipeId, decimal multiplier, IEnumerable<int> members)
    {
        Name = name;
        _members = [.. members];
        _recipeId = recipeId;
        _multiplier = multiplier;
        RaisePropertyChanged(nameof(RecipeId));
        RaisePropertyChanged(nameof(Multiplier));
        LayOut();
    }

    /// <summary>A product's name: as the copy has it, else as the batch last saved it.</summary>
    private string NameOf(int productId) =>
        Recipe?.Uses.FirstOrDefault(u => u.ProductId == productId)?.Product ?? _savedNames.GetValueOrDefault(productId) ?? $"Product {productId}";

    private List<string> StaleNames()
    {
        var using_ = Recipe?.Uses.Select(u => u.ProductId).ToHashSet() ?? [];
        return [.. _members.Where(id => !using_.Contains(id)).Select(NameOf).Order(StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>The products to tick, the kits and the shares, as the form stands.</summary>
    private void LayOut()
    {
        RaisePropertyChanged(nameof(Recipe));
        RaisePropertyChanged(nameof(MixName));
        _layout = null;
        Kits = [];
        Shares = [];
        Caption = string.Empty;
        var recipe = Recipe;
        MemberChoices =
        [
            .. (recipe?.Uses ?? []).Select(u => new MemberChoice(
                u.ProductId, u.Product, _members.Contains(u.ProductId), _view.HeldBy(recipe!.SubAssemblyId, u.ProductId, EditingId), false)),
            .. StaleNames().Select(name => new MemberChoice(_members.First(id => NameOf(id) == name), name, true, null, true)),
        ];
        if (recipe is null)
        {
            LayoutNote = RecipeId is null ? null : $"No product in production uses {MixName} now, so there's nothing to lay out.";
            return;
        }

        if (_view.Division.Groups.Count == 0)
        {
            LayoutNote = "There are no groups to weigh into. Add one on the Groups screen first.";
            return;
        }

        try
        {
            _layout = SavedBatchRules.LayOut(
                recipe, Multiplier, BatchCount, [.. _members.Select(id => (id, NameOf(id)))], _view.Divider, _view.Division.Groups);
        }
        catch (BusinessRuleException failure)
        {
            LayoutNote = failure.Message;
            return;
        }

        Kits = KitSheets.SectionsOf(_layout.Kits);
        Shares = [.. _layout.Shares.Where(s => s.AddIns.Count > 0).Select(s => new ShareSection(ShareTitle(s), s.AddIns))];
        var plain = _layout.Shares.Where(s => s.AddIns.Count == 0).Select(s => s.Product).ToList();
        Caption = $"{recipe.Role} · {KitSheets.Grams(recipe.RecipeWeight * Multiplier * BatchCount)} for {KitSheets.BatchesText(BatchCount)}"
            + (plain.Count == 0 ? string.Empty : $" · {string.Join(", ", plain)} {(plain.Count == 1 ? "takes" : "take")} it as it is");
        var notes = new[] { SavedBatchRules.StaleNote(_layout.Stale, recipe.Name), _layout.Kits.OverSplitNote }.OfType<string>().ToList();
        LayoutNote = notes.Count == 0 ? null : string.Join(" ", notes);
    }

    private string ShareTitle(MemberShare share) =>
        string.Create(CultureInfo.CurrentCulture, $"{share.Product}: per {KitSheets.Grams(_layout!.RecipeWeight)} of {MixName} taken");

    /// <summary>The kit sheet: the kits, then a table for each share that adds something, naming its lines' kits.</summary>
    private KitSheet Sheet() => new(
        Name.Trim().Length == 0 ? MixName : Name.Trim(),
        string.Create(CultureInfo.CurrentCulture, $"{MixName} × {Multiplier:0.##} · {Caption}"),
        [
            .. KitSheets.TablesOf(_layout!.Kits),
            .. Shares.Select(s => new KitSheetTable(s.Title, [.. s.Lines.Select(l => new KitSheetLine(l.Line.Ingredient, l.Line.Grams, l.Kit))], ShowsKit: true)),
        ],
        LayoutNote is { } note ? [note] : [],
        _view.Now);

    protected override SavedBatchFormSnapshot CaptureSnapshot() => new(EditingId, Name, RecipeId, Multiplier, [.. _members]);

    protected override void RestoreSnapshot(SavedBatchFormSnapshot snapshot, SavedBatchFormSnapshot? settledThen)
    {
        ErrorMessage = null;
        Fill(snapshot.Name, snapshot.RecipeId, snapshot.Multiplier, snapshot.Members);
    }

    protected override string UnsavedChangesName => Name.Trim().Length == 0 ? "the new saved batch" : Name.Trim();

    protected override Task SaveFormAsync() => SaveCommand.ExecuteAsync();

    protected override Task ReadListsAgainAsync() => LoadCommand.ExecuteAsync();

    protected override int ShowingRecordId => EditingId;

    protected override Task RevertToSavedAsync()
    {
        LoadIntoForm(SelectedRow);
        return Task.CompletedTask;
    }

    protected override int? FindRecordByName(string text) => RecordNameMatch.Best(_view.List.Rows, b => b.Name, text)?.Id;

    protected override bool ReplacesShowing(int id) => id != SelectedRow?.Id;

    protected override bool TrySelectRecord(int id)
    {
        if (_view.List.Rows.FirstOrDefault(b => b.Id == id) is not { } batch)
        {
            return false;
        }

        Pick(batch);
        return true;
    }

    bool IRecordScreen.OpenByName(string text) => _view.OpenByName(text);

    public void Dispose()
    {
    }
}
