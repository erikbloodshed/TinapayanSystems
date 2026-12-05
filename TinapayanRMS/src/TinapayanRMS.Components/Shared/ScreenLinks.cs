using System.Reactive.Linq;
using Microsoft.AspNetCore.Components;
using TinapayanRMS.Components.Printing;
using TinapayanRMS.Presentation.PriceSimulator;
using TinapayanRMS.Presentation.Printing;
using TinapayanRMS.Presentation.Products;
using TinapayanRMS.Presentation.RawMaterials;
using TinapayanRMS.Presentation.Reports;
using TinapayanRMS.Presentation.SubRecipes;

namespace TinapayanRMS.Components.Shared;

/// <summary>
/// One screen opening another: a Dependents tile (Raw Materials, Sub-Recipes) or a
/// double-clicked row (Reports, the Price Simulator) opens its product on Products; Sub-Recipes' New Product starts a product
/// there that links it; Raw Materials' New Made Ingredient starts its recipe on Sub-Recipes; a Reports row, or a made ingredient's tile on Sub-Recipes' Dependents, opens its material on Raw
/// Materials; a linked badge on Products, or a made ingredient's Made from badge, opens its sub-recipe on
/// Sub-Recipes; and a Print on Products opens the Print dialog with that choice. One per page the window loads, started by
/// the layout. The record goes into the screen's address, and the screen opens it from there.
/// </summary>
public sealed class ScreenLinks : IDisposable
{
    private readonly List<IDisposable> _subscriptions = [];

    public ScreenLinks(
        NavigationManager navigation,
        RawMaterialsState rawMaterials,
        SubRecipesState subRecipes,
        ProductsState products,
        ReportsState reports,
        PriceSimulatorState priceSimulator,
        PrintDialogState print,
        PrintPreviews previews)
    {
        _subscriptions.Add(subRecipes.ProductOpenRequests
            .Merge(rawMaterials.ProductOpenRequests)
            .Merge(reports.ProductOpenRequests)
            .Merge(priceSimulator.ProductOpenRequests)
            .Subscribe(productId => navigation.NavigateTo($"products/{productId}")));

        // Products waits for the load that showing it starts, so the sub-recipe is found as it's saved now.
        _subscriptions.Add(subRecipes.NewProductRequests.Subscribe(subRecipeId =>
        {
            products.StartNewProductFrom(subRecipeId);
            navigation.NavigateTo("products");
        }));

        // Raw Materials' New Made Ingredient: its recipe first, a new sub-recipe started once Sub-Recipes has loaded.
        _subscriptions.Add(rawMaterials.NewMadeIngredientRequests.Subscribe(categoryId =>
        {
            subRecipes.StartNewForMadeIngredient(categoryId);
            navigation.NavigateTo("sub-recipes");
        }));

        _subscriptions.Add(reports.RawMaterialOpenRequests
            .Merge(subRecipes.RawMaterialOpenRequests)
            .Subscribe(rawMaterialId => navigation.NavigateTo($"raw-materials/{rawMaterialId}")));

        _subscriptions.Add(products.SubRecipeOpenRequests
            .Merge(rawMaterials.SubRecipeOpenRequests)
            .Subscribe(subRecipeId => navigation.NavigateTo($"sub-recipes/{subRecipeId}")));

        _subscriptions.Add(products.PrintRequests.Subscribe(scope =>
        {
            print.Pick(scope);
            previews.ShowProducts();
        }));
    }

    public void Dispose()
    {
        foreach (var subscription in _subscriptions)
        {
            subscription.Dispose();
        }
    }
}
