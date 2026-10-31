using TinapayanPreweigh.ApplicationCore.Rms;

namespace TinapayanPreweigh.Tests.Common.Fixtures;

/// <summary>
/// TinapayanRMS's recipes for a ViewModel test, in memory: the one thing these tests stand in for, since RMS is another
/// app on another PC. The database under test is still real. Set <see cref="Unavailable"/> to have every call fail as an
/// RMS out of reach does.
/// </summary>
public sealed class FakeRmsRecipeSource : IRmsRecipeSource
{
    public RmsStatus Status { get; set; } = new("TinapayanRMS", 1);

    public List<RmsIngredient> Ingredients { get; } = [];

    public List<RmsCategory> Categories { get; } = [];

    public Dictionary<int, RmsMixDetail> Mixes { get; } = [];

    public List<RmsProduct> Products { get; } = [];

    public List<RmsSavedPlan> Plans { get; } = [];

    /// <summary>What <see cref="PlanAsync"/> answers, whatever it's asked; the orders it was asked for are kept in <see cref="PlanRequests"/>.</summary>
    public RmsPlanResult PlanResult { get; set; } = new([], [], []);

    public List<RmsPlanRequest> PlanRequests { get; } = [];

    /// <summary>When set, every call throws it, as RmsRecipeClient does when it can't reach RMS.</summary>
    public RmsUnavailableException? Unavailable { get; set; }

    public Task<RmsStatus> GetStatusAsync(CancellationToken cancellationToken) => Answer(Status);

    public Task<IReadOnlyList<RmsIngredient>> GetIngredientsAsync(CancellationToken cancellationToken) => Answer<IReadOnlyList<RmsIngredient>>([.. Ingredients]);

    public Task<IReadOnlyList<RmsCategory>> GetCategoriesAsync(CancellationToken cancellationToken) => Answer<IReadOnlyList<RmsCategory>>([.. Categories]);

    public Task<IReadOnlyList<RmsMix>> GetMixesAsync(CancellationToken cancellationToken) =>
        Answer<IReadOnlyList<RmsMix>>([.. Mixes.Values.Select(m => m.Mix).OrderBy(m => m.Name, StringComparer.Ordinal)]);

    public Task<RmsMixDetail> GetMixAsync(int id, CancellationToken cancellationToken) =>
        Mixes.TryGetValue(id, out var mix) ? Answer(mix) : throw new InvalidOperationException($"No mix {id} in the test's RMS.");

    public Task<IReadOnlyList<RmsProduct>> GetProductsAsync(CancellationToken cancellationToken) => Answer<IReadOnlyList<RmsProduct>>([.. Products]);

    public Task<IReadOnlyList<RmsSavedPlan>> GetPlansAsync(CancellationToken cancellationToken) => Answer<IReadOnlyList<RmsSavedPlan>>([.. Plans]);

    public Task<RmsPlanResult> PlanAsync(IReadOnlyList<RmsPlanOrder> orders, bool halfBatches, CancellationToken cancellationToken)
    {
        PlanRequests.Add(new RmsPlanRequest(orders, halfBatches));
        return Answer(PlanResult);
    }

    private Task<T> Answer<T>(T value) => Unavailable is { } failure ? Task.FromException<T>(failure) : Task.FromResult(value);
}
