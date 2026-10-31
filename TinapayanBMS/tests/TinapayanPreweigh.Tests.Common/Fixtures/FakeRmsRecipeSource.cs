using TinapayanPreweigh.ApplicationCore.Rms;

namespace TinapayanPreweigh.Tests.Common.Fixtures;

/// <summary>
/// TinapayanRMS's recipes for a test, in memory: the one thing these tests stand in for, since RMS is another app on another
/// PC. The database under test is still real: a test syncs from this into it (PersistenceTestBase.SyncAsync), as the app
/// does. Set <see cref="Unavailable"/> to have every call fail as an RMS out of reach does.
/// </summary>
public sealed class FakeRmsRecipeSource : IRmsRecipeSource
{
    public RmsStatus Status { get; set; } = new("TinapayanRMS", 1);

    public List<RmsIngredient> Ingredients { get; } = [];

    public List<RmsBomLine> Boms { get; } = [];

    public List<RmsCategory> Categories { get; } = [];

    public Dictionary<int, RmsMixDetail> Mixes { get; } = [];

    public List<RmsMaterial> Materials { get; } = [];

    public List<RmsProduct> Products { get; } = [];

    public List<RmsProductRecipe> Recipes { get; } = [];

    /// <summary>When set, every call throws it, as RmsRecipeClient does when it can't reach RMS.</summary>
    public RmsUnavailableException? Unavailable { get; set; }

    /// <summary>When set, only the product recipes fail, as RMS going away part way through a sync does.</summary>
    public RmsUnavailableException? RecipesUnavailable { get; set; }

    public Task<RmsStatus> GetStatusAsync(CancellationToken cancellationToken) => Answer(Status);

    public Task<IReadOnlyList<RmsIngredient>> GetIngredientsAsync(CancellationToken cancellationToken) => Answer<IReadOnlyList<RmsIngredient>>([.. Ingredients]);

    public Task<IReadOnlyList<RmsBomLine>> GetBomsAsync(CancellationToken cancellationToken) => Answer<IReadOnlyList<RmsBomLine>>([.. Boms]);

    public Task<IReadOnlyList<RmsCategory>> GetCategoriesAsync(CancellationToken cancellationToken) => Answer<IReadOnlyList<RmsCategory>>([.. Categories]);

    public Task<IReadOnlyList<RmsMaterial>> GetMaterialsAsync(CancellationToken cancellationToken) => Answer<IReadOnlyList<RmsMaterial>>([.. Materials]);

    public Task<IReadOnlyList<RmsMixDetail>> GetMixDetailsAsync(CancellationToken cancellationToken) =>
        Answer<IReadOnlyList<RmsMixDetail>>([.. Mixes.Values.OrderBy(m => m.Mix.Name, StringComparer.Ordinal)]);

    public Task<IReadOnlyList<RmsProduct>> GetProductsAsync(CancellationToken cancellationToken) => Answer<IReadOnlyList<RmsProduct>>([.. Products]);

    public Task<IReadOnlyList<RmsProductRecipe>> GetProductRecipesAsync(CancellationToken cancellationToken) =>
        RecipesUnavailable is { } failure ? Task.FromException<IReadOnlyList<RmsProductRecipe>>(failure) : Answer<IReadOnlyList<RmsProductRecipe>>([.. Recipes]);

    /// <summary>
    /// A product made of one section, at <paramref name="gramsPerPiece"/> a piece, of the mix <paramref name="mixId"/> as
    /// it's in <see cref="Mixes"/>, its section named for the mix's role: a product and its recipe at once.
    /// </summary>
    /// <param name="costing">Its price and cost; none when null.</param>
    /// <param name="packaging">Its packaging per sellable unit; none when null.</param>
    public void AddProduct(
        int id,
        string name,
        int mixId,
        decimal gramsPerPiece,
        int quantityRequired = 1,
        IReadOnlyList<RmsPlanLine>? addIns = null,
        string? category = null,
        RmsProductCosting? costing = null,
        IReadOnlyList<RmsPackagingPerUnit>? packaging = null,
        decimal wastagePercent = 0m)
    {
        var mix = Mixes[mixId];
        Products.Add(new RmsProduct(id, name, category, "Production", false, quantityRequired));
        Recipes.Add(new RmsProductRecipe(
            id,
            quantityRequired,
            [],
            [
                new RmsSection(
                    mixId,
                    mix.Mix.Role,
                    mix.Mix.OwnerProduct is null ? mix.Mix.Name : null,
                    mix.Mix.Role,
                    "WeightPerPiece",
                    gramsPerPiece,
                    [.. mix.Lines.Select(l => new RmsPlanLine(l.IngredientId, l.Ingredient, l.Grams))],
                    addIns ?? []),
            ],
            wastagePercent,
            packaging,
            false,
            costing));
    }

    private Task<T> Answer<T>(T value) => Unavailable is { } failure ? Task.FromException<T>(failure) : Task.FromResult(value);
}
