using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanSMS.ApplicationCore.Interfaces;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Presentation.Shared;
using TinapayanSMS.Presentation.Trees;
using ILogger = Serilog.ILogger;

namespace TinapayanSMS.Presentation.Products;

/// <summary>
/// The Products view: the products in folders by category (<see cref="List"/>), beside a strip of tabs, each a product's
/// form (<see cref="ProductForm"/>). As TinapayanRMS's record views.
/// </summary>
public sealed class ProductsState : RecordViewState<ProductForm>, IFolderedListHost<Product>
{
    private readonly IProductRepository _products;
    private readonly IProductCategoryRepository _categories;
    private readonly ILogger _logger;

    public ProductsState(IProductRepository products, IProductCategoryRepository categories, ILogger logger)
        : base(logger)
    {
        _products = products;
        _categories = categories;
        _logger = logger;
        List = new ProductsList(this);
        LoadCommand = new ScreenCommand(() => Runner.RunLoadAsync(LoadAsync));
        NewCommand = ScreenCommand.Of(() => OpenDraft(form => form.StartNew()));

        // The view opens on a blank form in its preview tab, as TinapayanRMS's record views do.
        Show(AddTab(isPreview: true));
    }

    public ProductsList List { get; }

    public override ScreenCommand LoadCommand { get; }

    public override ScreenCommand NewCommand { get; }

    private IReadOnlyList<ProductCategory> _categoryList = [];

    /// <summary>
    /// The product categories, by name, each with its code format (Settings → Product Categories): what a product's Category picker
    /// lists, and what a new product's code is taken from.
    /// </summary>
    public IReadOnlyList<ProductCategory> Categories
    {
        get => _categoryList;
        private set
        {
            if (RaiseAndSetIfChanged(ref _categoryList, value))
            {
                foreach (var tab in Tabs.All)
                {
                    tab.Form.CategoriesChanged();
                }
            }
        }
    }

    protected override RecordList ViewList => List;

    protected override ProductForm NewForm() => new(this, _products, _categories, _logger);

    /// <summary>Reads the categories again: after a product's Category picker added one.</summary>
    internal async Task ReadCategoriesAsync() => Categories = await _categories.GetAllAsync(CancellationToken.None);

    private async Task LoadAsync()
    {
        var products = await _products.GetAllAsync(CancellationToken.None);
        var categories = await _categories.GetAllAsync(CancellationToken.None);
        var forms = Tabs.All.Select(tab => tab.Form).ToList();
        var loads = forms.Select(form => (Form: form, Load: form.BeginLoad())).ToList();
        RefreshingEach(forms, () =>
        {
            ApplyRefresh(() =>
            {
                Categories = categories;
                List.TakeRows(products);
            });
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

    private void OpenFromList(Product product, bool keep = false) => OpenInTab(product.Id, keep, form => form.Pick(product));

    public override void OpenRecord(int id)
    {
        RecordToOpen = null;
        if (!List.Reveal(id))
        {
            RecordToOpen = id;
            return;
        }

        OpenFromList(List.Rows.First(p => p.Id == id));
    }

    public override bool OpenByName(string text)
    {
        if ((RecordNameMatch.Best(List.Rows, p => p.Name, text) ?? RecordNameMatch.Best(List.Rows, p => p.Code, text)) is not { } product)
        {
            return false;
        }

        OpenRecord(product.Id);
        return true;
    }

    internal Task DeleteAsync(int id, string name, ProductForm? asker) =>
        DeleteRecordAsync(id, asker, $"Delete {name}, with the customers' prices for it? A product on an order can't be deleted: untick Active instead.", () => _products.DeleteAsync(id, CancellationToken.None));

    int? IFolderedListHost<Product>.ShowingRecordId => Form?.EditingId is > 0 and var id ? id : null;

    void IFolderedListHost<Product>.Pick(Product record) => OpenFromList(record);

    void IFolderedListHost<Product>.KeepOpen(Product record) => OpenFromList(record, keep: true);

    void IFolderedListHost<Product>.StartNew() => OpenDraft(form => form.StartNew());
}
