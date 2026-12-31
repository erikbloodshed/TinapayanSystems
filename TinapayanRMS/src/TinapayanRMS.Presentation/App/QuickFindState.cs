using System.Collections.ObjectModel;
using System.Globalization;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanRMS.Domain.Enums;
using ILogger = Serilog.ILogger;
using TinapayanRMS.UseCases.QuickFind;

namespace TinapayanRMS.Presentation.App;

/// <summary>
/// What Find can open: its address, its name, what it is ("Raw Material", "Made Ingredient", "Sub-Recipe", "Product",
/// "Screen") and what goes beside it: its category, a sub-recipe's role, or a screen's module of the Menu.
/// </summary>
public sealed record QuickFindResult(string Address, string Name, string Kind, string? Group)
{
    /// <summary>Another name it's found by as well: a screen's on its tab, where the Menu's is another.</summary>
    public string? OtherName { get; init; }
}

/// <summary>
/// Find (Ctrl+K): one box over the names of every raw material,
/// standalone sub-recipe, product and screen, whatever screen is showing, and the one picked opened at its own address. A sub-recipe a product owns isn't one: it's opened with its product. The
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

    /// <summary>The app's screens, found by name as the records are.</summary>
    public IReadOnlyList<QuickFindResult> Screens { get; set; } = [];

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

    private string? _resultsNote;

    /// <summary>Under the list: what to do with nothing typed, that nothing matched, or that only the best are listed.</summary>
    public string? ResultsNote
    {
        get => _resultsNote;
        private set => RaiseAndSetIfChanged(ref _resultsNote, value);
    }

    /// <summary>
    /// The records whose names hold every word of <paramref name="query"/>, ignoring case and accents, best first: the name
    /// that's exactly it, then names starting with it, then names with a word starting with its first word, then the rest;
    /// among equals, by name. One with another name (<see cref="QuickFindResult.OtherName"/>) goes by the better of the two.
    /// Nothing for a query of only spaces.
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
        int? RankOf(string? name) =>
            name is null || !words.All(word => compare.IndexOf(name, word, Loose) >= 0) ? null
            : compare.Compare(name, wanted, Loose) == 0 ? 0
            : compare.IsPrefix(name, wanted, Loose) ? 1
            : WordsOf(name).Any(w => compare.IsPrefix(w, words[0], Loose)) ? 2
            : 3;

        return
        [
            .. records
                .Select(r => (Record: r, Rank: (RankOf(r.Name), RankOf(r.OtherName)) switch
                {
                    (int name, int other) => Math.Min(name, other),
                    var (name, other) => name ?? other,
                }))
                .Where(m => m.Rank is not null)
                .OrderBy(m => m.Rank)
                .ThenBy(m => m.Record.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(m => m.Record.Address, StringComparer.Ordinal)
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
                AddressOf("raw-materials", m.Id), m.Name, m.Source == RawMaterialSource.Made ? "Made Ingredient" : "Raw Material", m.Category?.Name)),
            .. subRecipes.Select(s => new QuickFindResult(AddressOf("sub-recipes", s.Id), s.Name, "Sub-Recipe", s.Role?.Name)),
            .. products.Select(p => new QuickFindResult(AddressOf("products", p.Id), p.Name, "Product", p.Category?.Name)),
        ];
        Filter();
    }

    private static string AddressOf(string screen, int id) => string.Create(CultureInfo.InvariantCulture, $"{screen}/{id}");

    private void Filter()
    {
        var matches = Match([.. Screens, .. _records], Query);
        Results.Clear();
        foreach (var match in matches.Take(MostShown))
        {
            Results.Add(match);
        }

        SelectedResult = Results.FirstOrDefault();
        ResultsNote = Query.Trim().Length == 0 ? null
            : matches.Count == 0 ? $"No matches for \"{Query.Trim()}\"."
            : matches.Count > MostShown ? $"Best {MostShown} of {matches.Count}. Refine the search."
            : null;
    }
}
