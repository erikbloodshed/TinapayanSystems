using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.Presentation.Shared;
using ILogger = Serilog.ILogger;

namespace TinapayanBMS.Presentation.Products;

/// <summary>
/// The Products view: TinapayanRMS's production-stage products, the current product list an order is checked against
/// (SOP-PRD-001, step 2), in folders by category (<see cref="List"/>), beside a strip of tabs, each a product's form
/// (<see cref="ProductForm"/>) with the rule TinapayanBMS keeps for it. As the Mixes view: there's no New, the products
/// being RMS's, read from the copy the last sync made.
/// </summary>
public sealed class ProductsState : RecordViewState<ProductForm>, IProductsListHost
{
    private readonly IRecipeCopyRepository _recipes;
    private readonly IProductRuleRepository _rules;
    private readonly ILogger _logger;

    public ProductsState(IRecipeCopyRepository recipes, IProductRuleRepository rules, IViewStateStore viewStateStore, ILogger logger)
        : base(logger)
    {
        _recipes = recipes;
        _rules = rules;
        _logger = logger;
        List = new ProductsList(this, viewStateStore);
        LoadCommand = new ScreenCommand(() => Runner.RunLoadAsync(LoadAsync));
        NewCommand = new ScreenCommand(() => Task.CompletedTask, () => false);
    }

    public ProductsList List { get; }

    /// <summary>Reads the products and their rules again, and merges them into the list and every open form.</summary>
    public override ScreenCommand LoadCommand { get; }

    /// <summary>Never enabled: a product is added in RMS.</summary>
    public override ScreenCommand NewCommand { get; }

    protected override RecordList ViewList => List;

    protected override ProductForm NewForm() => new(this, _rules, _logger);

    private async Task LoadAsync()
    {
        var products = await _recipes.GetProductsAsync(CancellationToken.None);
        var rules = (await _rules.GetAllAsync(CancellationToken.None)).ToDictionary(r => r.RmsProductId);
        var rows = products
            .Where(p => p.Stage == RmsStages.Production)
            .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(p => new ProductRow(p, rules.GetValueOrDefault(p.Id)))
            .ToList();
        var forms = Tabs.All.Select(tab => tab.Form).ToList();
        var loads = forms.Select(form => (Form: form, Load: form.BeginLoad())).ToList();
        RefreshingEach(forms, () =>
        {
            ApplyRefresh(() => List.TakeRows(rows));
            foreach (var (form, load) in loads)
            {
                form.TakeLoad(load);
            }
        });
        foreach (var (form, load) in loads)
        {
            form.EndLoad(load);
        }

        OpenRecordWaiting();
    }

    private void OpenFromList(ProductRow product, bool keep = false) => OpenInTab(product.Id, keep, form => form.Pick(product));

    /// <summary>IRecordOpener: the product in the view's address (Back, Forward, Find).</summary>
    public override void OpenRecord(int id)
    {
        RecordToOpen = null;
        if (List.Rows.FirstOrDefault(p => p.Id == id) is not { } product)
        {
            RecordToOpen = id;
            return;
        }

        if (List.VisibleRows.All(p => p.Id != id))
        {
            List.SearchText = string.Empty;
        }

        OpenFromList(product);
    }

    public override bool OpenByName(string text)
    {
        if (RecordNameMatch.Best(List.Rows, p => p.Name, text) is not { } product)
        {
            return false;
        }

        OpenRecord(product.Id);
        return true;
    }

    ProductRow? IProductsListHost.SelectedRow => Form?.SelectedRow;

    void IProductsListHost.Pick(ProductRow product) => OpenFromList(product);

    void IProductsListHost.KeepOpen(ProductRow product) => OpenFromList(product, keep: true);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            List.Dispose();
        }

        base.Dispose(disposing);
    }
}
