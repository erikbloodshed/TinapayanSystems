using System.Reactive.Linq;
using Tinapayan.Shared.Components.Workspace;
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
/// the layout. What's opened has a tab beside the one it's opened from, or is gone to in the tab that has it
/// (WorkspaceState.OpenBeside); a record goes into the screen's address, and the screen opens it from there.
/// </summary>
public sealed class ScreenLinks : IDisposable
{
    private readonly List<IDisposable> _subscriptions = [];

    public ScreenLinks(
        WorkspaceState workspace,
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
            .Subscribe(productId => workspace.OpenBeside($"products/{productId}")));

        // Products waits for the load that showing it starts, so the sub-recipe is found as it's saved now. With no room for its
        // tab nothing is asked for: it would start whenever Products showed next.
        _subscriptions.Add(subRecipes.NewProductRequests.Subscribe(subRecipeId =>
        {
            if (workspace.OpenBeside("products"))
            {
                products.StartNewProductFrom(subRecipeId);
            }
        }));

        // Raw Materials' New Made Ingredient: its recipe first, a new sub-recipe started once Sub-Recipes has loaded.
        _subscriptions.Add(rawMaterials.NewMadeIngredientRequests.Subscribe(categoryId =>
        {
            if (workspace.OpenBeside("sub-recipes"))
            {
                subRecipes.StartNewForMadeIngredient(categoryId);
            }
        }));

        _subscriptions.Add(reports.RawMaterialOpenRequests
            .Merge(subRecipes.RawMaterialOpenRequests)
            .Subscribe(rawMaterialId => workspace.OpenBeside($"raw-materials/{rawMaterialId}")));

        _subscriptions.Add(products.SubRecipeOpenRequests
            .Merge(rawMaterials.SubRecipeOpenRequests)
            .Subscribe(subRecipeId => workspace.OpenBeside($"sub-recipes/{subRecipeId}")));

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
