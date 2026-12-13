using System.Collections.ObjectModel;
using System.Globalization;
using ILogger = Serilog.ILogger;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.UseCases.QuickFind;

namespace TinapayanMMS.Presentation.App;


/// <summary>
/// Find (Ctrl+K): one box over the names of every item and supplier and the numbers of every form the user may see,
/// whatever screen is showing, and the record picked opened at its own address, as a link from another screen opens one;
/// a release (MIS) opens with its requisition. The records are read each time the dialog opens (<see cref="LoadCommand"/>),
/// so a name or number saved since is found.
/// </summary>
public sealed class QuickFindState : ScreenState
{
    /// <summary>The most matches listed: the best first, so a longer name can always be typed to reach the rest.</summary>
    public const int MostShown = 50;

    private const CompareOptions Loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

    private readonly IQuickFindQueries _queries;
    private IReadOnlyList<FoundRecord> _records = [];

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
    public ObservableCollection<FoundRecord> Results { get; } = [];

    private FoundRecord? _selectedResult;

    /// <summary>The match Enter opens: the best one each time the list changes, then wherever Up and Down move it.</summary>
    public FoundRecord? SelectedResult
    {
        get => _selectedResult;
        set => RaiseAndSetIfChanged(ref _selectedResult, value);
    }

    private string? _resultsNote = "Type part of a name, or of a form's number.";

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
    public static IReadOnlyList<FoundRecord> Match(IEnumerable<FoundRecord> records, string query)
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
                .ThenBy(m => m.Record.Address, StringComparer.Ordinal)
                .Select(m => m.Record),
        ];
    }

    private static string[] WordsOf(string name) =>
        name.Split([.. name.Where(c => !char.IsLetterOrDigit(c)).Distinct()], StringSplitOptions.RemoveEmptyEntries);

    private async Task LoadAsync()
    {
        _records = await _queries.ReadAsync(CancellationToken.None);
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
        ResultsNote = Query.Trim().Length == 0 ? "Type part of a name, or of a form's number."
            : matches.Count == 0 ? $"No item, supplier or form is named or numbered anything like \"{Query.Trim()}\"."
            : matches.Count > MostShown ? $"The best {MostShown} of {matches.Count}: type more of the name to narrow them."
            : null;
    }
}
