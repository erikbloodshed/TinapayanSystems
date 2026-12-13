using System.Collections.ObjectModel;
using System.Globalization;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanRMS.Domain.Enums;
using ILogger = Serilog.ILogger;
using TinapayanRMS.Presentation.Shared;
using TinapayanRMS.UseCases.QuickFind;

namespace TinapayanRMS.Presentation.App;

/// <summary>
/// One record Find can open: the screen it's on and its id there, its name, what it is ("Raw Material", "Made Ingredient",
/// "Sub-Recipe", "Product") and its category, or a sub-recipe's role.
/// </summary>
public sealed record QuickFindResult(AppScreen Screen, int Id, string Name, string Kind, string? Group);

/// <summary>
/// Find (Ctrl+K): one box over the names of every raw material,
/// standalone sub-recipe and product, whatever screen is showing, and the record picked opened on its own screen as a link
/// from another screen opens one, by its address. A sub-recipe a product owns isn't one: it's opened with its product. The
/// records are read each time the dialog opens (<see cref="LoadCommand"/>), so a name saved since is found.
/// </summary>
public sealed class QuickFindState : ScreenState
{
    /// <summary>The most matches listed: the best first, so a longer name can always be typed to reach the rest.</summary>
    public const int MostShown = 50;

    private const CompareOptions Loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

    private readonly IQuickFindQueries _queries;
    private IReadOnlyList<QuickFindResult> _records = [];

    public QuickFindState(IQuickFindQueries queries, ILogger logger)
        : base(logger)
    {
        _queries = queries;
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(LoadAsync));
    }

    /// <summary>Reads every record's name, then lists what <see cref="Query"/> matches.</summary>
    public ScreenCommand LoadCommand { get; }

    private string _query = string.Empty;

    /// <summary>What's typed: every word of it is somewhere in a match's name, ignoring case and accents.</summary>
    public string Query
    {
        get => _query;
        set
        {
            RaiseAndSetIfChanged(ref _query, value ?? string.Empty);
            Filter();
        }
    }

    /// <summary>The records <see cref="Query"/> matches, best first (<see cref="Match"/>), at most <see cref="MostShown"/>.</summary>
    public ObservableCollection<QuickFindResult> Results { get; } = [];

    private QuickFindResult? _selectedResult;

    /// <summary>The match Enter opens: the best one each time the list changes, then wherever Up and Down move it.</summary>
    public QuickFindResult? SelectedResult
    {
        get => _selectedResult;
        set => RaiseAndSetIfChanged(ref _selectedResult, value);
    }

    private string? _resultsNote = "Type part of a name.";

    /// <summary>Under the list: what to do with nothing typed, that nothing matched, or that only the best are listed.</summary>
    public string? ResultsNote
    {
        get => _resultsNote;
        private set => RaiseAndSetIfChanged(ref _resultsNote, value);
    }

    /// <summary>
    /// The records whose names hold every word of <paramref name="query"/>, ignoring case and accents, best first: the name
    /// that's exactly it, then names starting with it, then names with a word starting with its first word, then the rest;
    /// among equals, by name. Nothing for a query of only spaces.
    /// </summary>
    public static IReadOnlyList<QuickFindResult> Match(IEnumerable<QuickFindResult> records, string query)
    {
        var wanted = query.Trim();
        var words = wanted.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return [];
        }

        var compare = CultureInfo.CurrentCulture.CompareInfo;
        return
        [
            .. records
                .Where(r => words.All(word => compare.IndexOf(r.Name, word, Loose) >= 0))
                .Select(r => (Record: r, Rank:
                    compare.Compare(r.Name, wanted, Loose) == 0 ? 0
                    : compare.IsPrefix(r.Name, wanted, Loose) ? 1
                    : WordsOf(r.Name).Any(w => compare.IsPrefix(w, words[0], Loose)) ? 2
                    : 3))
                .OrderBy(m => m.Rank)
                .ThenBy(m => m.Record.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(m => m.Record.Screen)
                .Select(m => m.Record),
        ];
    }

    private static string[] WordsOf(string name) =>
        name.Split([.. name.Where(c => !char.IsLetterOrDigit(c)).Distinct()], StringSplitOptions.RemoveEmptyEntries);

    private async Task LoadAsync()
    {
        var (rawMaterials, subRecipes, products) = await _queries.ReadAsync(CancellationToken.None);
        _records =
        [
            .. rawMaterials.Select(m => new QuickFindResult(
                AppScreen.RawMaterials, m.Id, m.Name, m.Source == RawMaterialSource.Made ? "Made Ingredient" : "Raw Material", m.Category?.Name)),
            .. subRecipes.Select(s => new QuickFindResult(AppScreen.SubRecipes, s.Id, s.Name, "Sub-Recipe", s.Role?.Name)),
            .. products.Select(p => new QuickFindResult(AppScreen.Products, p.Id, p.Name, "Product", p.Category?.Name)),
        ];
        Filter();
    }

    private void Filter()
    {
        var matches = Match(_records, Query);
        Results.Clear();
        foreach (var match in matches.Take(MostShown))
        {
            Results.Add(match);
        }

        SelectedResult = Results.FirstOrDefault();
        ResultsNote = Query.Trim().Length == 0 ? "Type part of a name."
            : matches.Count == 0 ? $"No raw material, sub-recipe or product is named anything like \"{Query.Trim()}\"."
            : matches.Count > MostShown ? $"The best {MostShown} of {matches.Count}: type more of the name to narrow them."
            : null;
    }
}
