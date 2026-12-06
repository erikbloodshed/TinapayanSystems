using System.Reactive;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Presentation.Printing;
using TinapayanRMS.Presentation.Shared;
using TinapayanRMS.UseCases.Batches;
using ILogger = Serilog.ILogger;

namespace TinapayanRMS.Presentation.Batches;

/// <summary>
/// Batches' Saved tab: the saved batches (ProductionBatch), and a form for the one picked or a new one: its name, its recipe
/// (picked for a new one, fixed once saved), how many of the recipe one batch is, and the products and made ingredients
/// ticked to share it, of those that use the recipe. Under it the batch is laid out as the form stands, for as many batches
/// as typed, to print as a kit sheet. Its unsaved changes are asked about before another batch or a new one takes the form,
/// and as the window closes (an IOpenForms of its own).
/// </summary>
public sealed class SavedBatchesState : ScreenState, IOpenForms, IUnsavedChangesScreen, IRecordScreen
{
    private readonly IProductionBatchQueries _queries;
    private readonly IProductionBatchEditor _editor;
    private readonly Derived<ProductionBatchLayout?> _layout;
    private ProductionBatchesRead? _read;
    private bool _shown;

    // What the form held when it was last shown, a saved batch or a blank new one: Save is offered while it differs.
    private FormValues _opened = FormValues.Blank;

    // The members ticked, in the order they were ticked.
    private readonly List<RecordRef> _ticked = [];

    public SavedBatchesState(IProductionBatchQueries queries, IProductionBatchEditor editor, ILogger logger)
        : base(logger)
    {
        _queries = queries;
        _editor = editor;
        _layout = new Derived<ProductionBatchLayout?>(LayOut, () => RaisePropertyChanged(nameof(Layout)));
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(async () => TakeLoad(await _queries.ReadAsync(CancellationToken.None))));
        NewCommand = new ScreenCommand(() => RunSafelyAsync(async () =>
        {
            if (await ResolveUnsavedChangesAsync(revert: false))
            {
                Show(null);
            }
        }));
        SaveCommand = new ScreenCommand(() => RunSafelyAsync(async () => await SaveAsync()), () => HasUnsavedChanges);
        DeleteCommand = new ScreenCommand(DeleteAsync, () => SelectedBatch is not null);
        PrintCommand = new ScreenCommand(
            () => RunSafelyAsync(async () => await ShowPrint.Handle(KitSheet.Of(FormName, PickedSource!, Multiplier!.Value, Layout!, Kits, BatchCount!.Value, DateTime.Now))),
            () => Layout is not null);
    }

    /// <summary>Every saved batch, by name.</summary>
    public TableRows<SavedBatch> Batches { get; } = [];

    private SavedBatch? _selectedBatch;
    /// <summary>The saved batch the form holds, as it was read when the form took it; null for a new one.</summary>
    public SavedBatch? SelectedBatch
    {
        get => _selectedBatch;
        private set
        {
            if (RaiseAndSetIfChanged(ref _selectedBatch, value))
            {
                RaisePropertyChanged(nameof(IsNew));
                DeleteCommand.Refresh();
            }
        }
    }

    /// <summary>Whether the form holds a batch not saved yet, whose recipe can still be picked.</summary>
    public bool IsNew => SelectedBatch is null;

    /// <summary>What the form's batch is called in a question or a message: its name, or "the new batch".</summary>
    public string FormName => string.IsNullOrWhiteSpace(Name) ? (IsNew ? "the new batch" : SelectedBatch!.Name) : Name.Trim();

    private string _name = string.Empty;
    /// <summary>The batch's name, as typed.</summary>
    public string Name
    {
        get => _name;
        set
        {
            if (RaiseAndSetIfChanged(ref _name, value ?? string.Empty))
            {
                FormChanged();
            }
        }
    }

    /// <summary>The recipes a batch can be saved of, by role then name: each something uses now.</summary>
    public IReadOnlyList<BatchRecipe> Recipes => _read?.Recipes ?? [];

    private int? _recipeId;
    /// <summary>The recipe the form's batch mixes, among <see cref="Recipes"/>; null when none is picked, or nothing uses a saved batch's now.</summary>
    public BatchRecipe? PickedRecipe => _recipeId is { } id ? Recipes.FirstOrDefault(r => r.Recipe.SubRecipeId == id) : null;

    /// <summary>The recipe's name, as the form shows it once it's fixed (a saved batch's).</summary>
    public string? RecipeName => PickedSource?.Name;

    /// <summary>
    /// Picks the recipe of a new batch, the user's pick: what was ticked goes, and an empty name takes the recipe's. A saved
    /// batch's recipe is fixed, so it's left alone.
    /// </summary>
    public void PickRecipe(BatchRecipe? recipe)
    {
        if (!IsNew || recipe?.Recipe.SubRecipeId == _recipeId)
        {
            return;
        }

        _recipeId = recipe?.Recipe.SubRecipeId;
        _ticked.Clear();
        if (recipe is not null && string.IsNullOrWhiteSpace(Name))
        {
            _name = recipe.Recipe.Name;
            RaisePropertyChanged(nameof(Name));
        }

        RaisePropertyChanged(nameof(PickedRecipe));
        RaisePropertyChanged(nameof(RecipeName));
        RaisePropertyChanged(nameof(MemberChoices));
        FormChanged();
    }

    private decimal? _multiplier = 1m;
    /// <summary>How many of the recipe one batch is: 2.5 mixes its lines times 2.5.</summary>
    public decimal? Multiplier
    {
        get => _multiplier;
        set
        {
            if (RaiseAndSetIfChanged(ref _multiplier, value))
            {
                FormChanged();
            }
        }
    }

    /// <summary>
    /// What can share the batch: each use of its recipe, by name, ticked or not, and one in another saved batch saying which
    /// (it can't be ticked here); then any member the batch was saved with that no longer uses the recipe, ticked and stale.
    /// </summary>
    public IReadOnlyList<MemberChoice> MemberChoices
    {
        get
        {
            var uses = PickedRecipe?.Uses ?? [];
            List<MemberChoice> choices =
            [
                .. uses.Select(u => new MemberChoice(
                    u.Member,
                    _ticked.Contains(u.Member.Owner),
                    u.HeldById is { } heldBy && heldBy != SelectedBatch?.Id ? u.HeldByName : null,
                    IsStale: false)),
            ];
            var named = SelectedBatch?.Members.ToDictionary(m => m.Owner) ?? [];
            foreach (var owner in _ticked.Where(t => uses.All(u => u.Member.Owner != t)))
            {
                choices.Add(new MemberChoice(named.GetValueOrDefault(owner) ?? new BatchMember(owner, ProductionBatchQueries.MissingName(owner)), true, null, IsStale: true));
            }

            return choices;
        }
    }

    /// <summary>Ticks <paramref name="owner"/> to share the batch, or unticks it: the user's tick. One held by another saved batch isn't ticked.</summary>
    public void Tick(RecordRef owner, bool ticked)
    {
        if (ticked && MemberChoices.Any(c => c.Member.Owner == owner && c.HeldBy is not null))
        {
            return;
        }

        var changed = ticked ? !_ticked.Contains(owner) : _ticked.Remove(owner);
        if (!changed)
        {
            return;
        }

        if (ticked)
        {
            _ticked.Add(owner);
        }

        RaisePropertyChanged(nameof(MemberChoices));
        FormChanged();
    }

    private decimal? _batchCount = 1m;
    /// <summary>How many batches the kits are for: 1 to start with, never saved.</summary>
    public decimal? BatchCount
    {
        get => _batchCount;
        set
        {
            if (RaiseAndSetIfChanged(ref _batchCount, value))
            {
                _layout.Invalidate();
                PrintCommand.Refresh();
            }
        }
    }

    /// <summary>The batch as the form stands, laid out for <see cref="BatchCount"/> batches; null without a recipe, a multiplier or a count above 0.</summary>
    public ProductionBatchLayout? Layout => _layout.Value;

    /// <summary>Each ticked member that no longer uses the recipe, as the kit sheet says it.</summary>
    public IReadOnlyList<string> Warnings => Layout is { } layout && PickedSource is { } recipe ? KitSheet.StaleWarningsOf(layout, recipe) : [];

    /// <summary>What a member's extras are stated against, as the kit sheet says it: "per 910.0 g of Sweet Dough taken".</summary>
    public string? ShareCaption => Layout is { } layout && PickedSource is { } recipe ? KitSheet.ShareCaption(layout, recipe) : null;

    /// <summary>The kits, in their order.</summary>
    public IReadOnlyList<Kit> Kits => _read?.Kits ?? [];

    /// <summary>What a kit is called: its name, or the batch's own, its recipe's.</summary>
    public string KitNameOf(Kit? kit) => kit?.Name ?? PickedSource?.Name ?? "Own kit";

    /// <summary>Runs whenever the tab is drawn (ScreenBase), and as Settings closes over it.</summary>
    public ScreenCommand LoadCommand { get; }

    /// <summary>New: a blank batch in the form, once its changes have been asked about.</summary>
    public ScreenCommand NewCommand { get; }

    /// <summary>Save: the form's batch, new or saved before; offered while the form has changes.</summary>
    public ScreenCommand SaveCommand { get; }

    /// <summary>Delete: the saved batch the form holds, once asked.</summary>
    public ScreenCommand DeleteCommand { get; }

    /// <summary>Print Kit Sheet: the batch as the form stands, for <see cref="BatchCount"/> batches.</summary>
    public ScreenCommand PrintCommand { get; }

    /// <summary>Input: the kit sheet, which the screen shows in the Print dialog (PrintPreviews).</summary>
    public Interaction<TablePrintout, Unit> ShowPrint { get; } = new();

    /// <summary>Whether the form holds anything Save would write.</summary>
    public bool HasUnsavedChanges => CurrentValues() != _opened;

    /// <summary>Picks <paramref name="batch"/> into the form, once the form's changes have been asked about: a row's click.</summary>
    public Task PickAsync(SavedBatch batch) => RunSafelyAsync(async () =>
    {
        if (batch.Id != SelectedBatch?.Id && await ResolveUnsavedChangesAsync(revert: false))
        {
            Show(batch);
        }
    });

    /// <summary>Picks the saved batch <paramref name="text"/> names best, as the Vim keys' <c>:e name</c> does; false when none does.</summary>
    public bool OpenByName(string text)
    {
        if (RecordNameMatch.Best(Batches, b => b.Name, text) is not { } batch)
        {
            return false;
        }

        _ = PickAsync(batch);
        return true;
    }

    /// <inheritdoc/>
    public Task<bool> ResolveUnsavedChangesAsync(bool revert) => AskAboutUnsavedChangesAsync(
        HasUnsavedChanges,
        FormName,
        SaveAsync,
        revert
            ? () =>
            {
                Show(SelectedBatch);
                return Task.CompletedTask;
            }
            : null);

    // The window's closing asks about this form as it does a record view's tabs (UnsavedChangesGuard).
    IReadOnlyList<IUnsavedChangesScreen> IOpenForms.OpenForms => [this];

    RecordKind IOpenForms.Kind => RecordKind.ProductionBatches;

    /// <summary>
    /// A refusal as saved since reads the batches again and shows the form's batch as it is now (or the first, when it's
    /// gone): what's typed goes, as a move on Worked Out shows its lines as they are now, and the next Save is checked
    /// against what's shown.
    /// </summary>
    protected override async Task<Exception> OnActionFailedAsync(Exception failure)
    {
        if (failure is SavedSinceException && SelectedBatch is { } open)
        {
            try
            {
                TakeLoad(await _queries.ReadAsync(CancellationToken.None), batches => batches.FirstOrDefault(b => b.Id == open.Id) ?? FirstOf(batches));
            }
            catch (Exception ex)
            {
                return ex;
            }
        }

        return failure;
    }

    /// <summary>Saves the form's batch, then reads the batches again and shows it as saved. Refused as the editor refuses it.</summary>
    private async Task<bool> SaveAsync()
    {
        if (PickedSource is not { } recipe)
        {
            throw new BusinessRuleException("Pick the recipe the batch mixes.");
        }

        if (Multiplier is not { } multiplier)
        {
            throw new BusinessRuleException(ProductionBatchRules.MultiplierText);
        }

        var id = await _editor.SaveAsync(
            new ProductionBatchDraft(SelectedBatch?.Id ?? 0, Name, recipe.SubRecipeId, multiplier, [.. TickedInOrder()], SelectedBatch?.UpdatedAt),
            CancellationToken.None);
        TakeLoad(await _queries.ReadAsync(CancellationToken.None), batches => batches.FirstOrDefault(b => b.Id == id));
        SuccessMessage = $"{FormName} was saved.";
        return true;
    }

    private Task DeleteAsync() => SelectedBatch is not { } batch
        ? Task.CompletedTask
        : RunWithConfirmationAsync(
            $"Delete the saved batch {batch.Name}?\n\nIts recipe and products stay as they are.",
            async () =>
            {
                await _editor.DeleteAsync(batch.Id, CancellationToken.None);
                TakeLoad(await _queries.ReadAsync(CancellationToken.None), FirstOf);
                SuccessMessage = $"{batch.Name} was deleted.";
            });

    /// <summary>
    /// Takes a read in: the list, the recipes and the kits. The form shows <paramref name="pick"/>'s batch when given (after a
    /// save or a delete), the first on the tab's first read, or the saved batch it holds as read again, while it has no
    /// changes; a new batch, or one with changes, keeps what's typed, and only what can share it follows.
    /// </summary>
    private void TakeLoad(ProductionBatchesRead read, Func<IReadOnlyList<SavedBatch>, SavedBatch?>? pick = null)
    {
        var dirty = HasUnsavedChanges;
        _read = read;
        ApplyRefresh(() => Batches.ReplaceWith(read.Batches));
        if (pick is not null)
        {
            Show(pick(Batches));
        }
        else if (!_shown)
        {
            Show(Batches.FirstOrDefault());
        }
        else if (SelectedBatch is { } open && !dirty)
        {
            Show(Batches.FirstOrDefault(b => b.Id == open.Id) ?? Batches.FirstOrDefault());
        }

        RaisePropertyChanged(nameof(Recipes));
        RaisePropertyChanged(nameof(PickedRecipe));
        RaisePropertyChanged(nameof(RecipeName));
        RaisePropertyChanged(nameof(MemberChoices));
        RaisePropertyChanged(nameof(Kits));
        FormChanged();
    }

    private static SavedBatch? FirstOf(IReadOnlyList<SavedBatch> batches) => batches.Count > 0 ? batches[0] : null;

    /// <summary>Puts <paramref name="batch"/> in the form as saved, or a blank new one for null.</summary>
    private void Show(SavedBatch? batch)
    {
        _shown = true;
        SelectedBatch = batch;
        _name = batch?.Name ?? string.Empty;
        _recipeId = batch?.Recipe.SubRecipeId;
        _multiplier = batch?.Multiplier ?? 1m;
        _ticked.Clear();
        _ticked.AddRange(batch?.Members.Select(m => m.Owner) ?? []);
        _opened = CurrentValues();
        RaisePropertyChanged(nameof(Name));
        RaisePropertyChanged(nameof(Multiplier));
        RaisePropertyChanged(nameof(PickedRecipe));
        RaisePropertyChanged(nameof(RecipeName));
        RaisePropertyChanged(nameof(MemberChoices));
        FormChanged();
    }

    private void FormChanged()
    {
        _layout.Invalidate();
        RaisePropertyChanged(nameof(HasUnsavedChanges));
        RaisePropertyChanged(nameof(FormName));
        SaveCommand.Refresh();
        PrintCommand.Refresh();
    }

    /// <summary>The recipe as the batch mixes it: the picked one's, or a saved batch's as read with it when nothing uses it now.</summary>
    private BatchSource? PickedSource =>
        PickedRecipe?.Recipe ?? (SelectedBatch is { } batch && batch.Recipe.SubRecipeId == _recipeId ? batch.Recipe : null);

    // The ticked members in the order they're listed, the stale last: the order they're saved in.
    private IEnumerable<RecordRef> TickedInOrder() => MemberChoices.Where(c => c.IsTicked).Select(c => c.Member.Owner);

    private FormValues CurrentValues() => new(
        Name,
        _recipeId,
        _multiplier,
        string.Join(",", _ticked.Select(t => $"{t.Kind}{t.Id}").Order(StringComparer.Ordinal)));

    private ProductionBatchLayout? LayOut() =>
        _read is { } read && PickedSource is { } recipe && Multiplier is > 0m and var multiplier && BatchCount is > 0m and var count
            ? ProductionBatchRules.LayOut(recipe, multiplier, [.. MemberChoices.Where(c => c.IsTicked).Select(c => c.Member)], read.Uses, read.Kits, count)
            : null;

    /// <summary>The form's values, as Save is offered against: the members as a set.</summary>
    private sealed record FormValues(string Name, int? RecipeId, decimal? Multiplier, string Members)
    {
        public static readonly FormValues Blank = new(string.Empty, null, 1m, string.Empty);
    }
}

/// <summary>
/// A product or made ingredient that can share a saved batch, as the Saved tab lists it: whether it's ticked, the other
/// saved batch holding it (then it can't be), and whether it no longer uses the recipe.
/// </summary>
public sealed record MemberChoice(BatchMember Member, bool IsTicked, string? HeldBy, bool IsStale);
