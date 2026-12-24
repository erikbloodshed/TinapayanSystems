using System.Reactive.Subjects;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanRMS.ApplicationCore.Interfaces;

namespace TinapayanRMS.Presentation.SubRecipes;

/// <summary>
/// The Sub-Recipes screen's Dependents tab (through SubRecipesState.Dependents): the products linking the
/// sub-recipe the form shows and the made ingredients made from it, one tile each, which opens it. The screen says what to show as each sub-recipe is loaded.
/// </summary>
public sealed class SubRecipeDependents : ObservableState, IDisposable
{
    private const string NotUsedText = "No product uses it yet.";

    private readonly Subject<int> _productOpenRequests = new();
    private readonly Subject<int> _rawMaterialOpenRequests = new();

    public SubRecipeDependents()
    {
        OpenProductCommand = ScreenCommand.Of<int>(_productOpenRequests.OnNext);
        OpenRawMaterialCommand = ScreenCommand.Of<int>(_rawMaterialOpenRequests.OnNext);
    }

    private IReadOnlyList<LinkingProduct> _products = [];
    /// <summary>The products linking the sub-recipe the form shows, by name: one tile each, which opens it.</summary>
    public IReadOnlyList<LinkingProduct> Products
    {
        get => _products;
        private set => RaiseAndSetIfChanged(ref _products, value);
    }

    private IReadOnlyList<MadeIngredientUse> _madeIngredients = [];
    /// <summary>
    /// The made ingredients made from the sub-recipe the form shows, by name: one tile each, after the products, which
    /// opens it on Raw Materials.
    /// </summary>
    public IReadOnlyList<MadeIngredientUse> MadeIngredients
    {
        get => _madeIngredients;
        private set => RaiseAndSetIfChanged(ref _madeIngredients, value);
    }

    private string? _text = NotUsedText;
    /// <summary>What shows in place of the tiles while nothing uses it.</summary>
    public string? Text
    {
        get => _text;
        private set => RaiseAndSetIfChanged(ref _text, value);
    }

    /// <summary>A product's tile: asks for it to be opened, through <see cref="ProductOpenRequests"/>.</summary>
    public ScreenCommand<int> OpenProductCommand { get; }

    /// <summary>A made ingredient's tile: asks for it to be opened on Raw Materials, through <see cref="RawMaterialOpenRequests"/>.</summary>
    public ScreenCommand<int> OpenRawMaterialCommand { get; }

    /// <summary>
    /// The products the tiles ask to open, by id. ScreenLinks subscribes and opens each on the Products screen. Raised as the
    /// tile is clicked, not on the main-thread scheduler a command's own results wait for.
    /// </summary>
    public IObservable<int> ProductOpenRequests => _productOpenRequests;

    /// <summary>The made ingredients the tiles ask to open, by id. ScreenLinks subscribes and opens each on Raw Materials.</summary>
    public IObservable<int> RawMaterialOpenRequests => _rawMaterialOpenRequests;

    /// <summary>
    /// What uses the sub-recipe the form shows: <paramref name="products"/> linking it and <paramref name="madeIngredients"/>
    /// made from it.
    /// </summary>
    public void Show(IReadOnlyList<LinkingProduct> products, IReadOnlyList<MadeIngredientUse> madeIngredients)
    {
        Products = products;
        MadeIngredients = madeIngredients;
        Text = products.Count == 0 && madeIngredients.Count == 0 ? NotUsedText : null;
    }

    public void Dispose()
    {
        _productOpenRequests.Dispose();
        _rawMaterialOpenRequests.Dispose();
    }
}
