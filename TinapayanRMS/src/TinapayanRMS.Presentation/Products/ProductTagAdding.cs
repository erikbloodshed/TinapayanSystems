using System.Collections.ObjectModel;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Presentation.Shared;
using TinapayanRMS.UseCases.Products;

namespace TinapayanRMS.Presentation.Products;

/// <summary>What the Add Tags dialog says it's for: its heading, and a line naming the products the tags go on.</summary>
public sealed record AddTagsRequest(string Title, string Message);

/// <summary>What the list's Add Tags asks of the Products view (ProductsState).</summary>
internal interface IProductTagAddingHost : IScreenPartHost
{
    /// <summary>Every tag, by name: what the dialog offers.</summary>
    ObservableCollection<ProductTag> Tags { get; }

    /// <summary>A name typed into the dialog: the tag of that name in any case, or a new one, added at once.</summary>
    Task<ProductTag> AddTagAsync(string name);

    /// <summary>The open forms showing any of <paramref name="productIds"/>.</summary>
    IEnumerable<ProductForm> FormsHolding(IEnumerable<int> productIds);

    /// <summary>Reads the view's lists again, every form kept as it is: the list's tag search and the forms' tags follow.</summary>
    Task LoadAsync();
}

/// <summary>
/// Add Tags on the Products list's menu (ProductsState.TagAdding): asks which tags to add to the products picked (one or
/// several, <see cref="PromptForTags"/>), then adds them to each at once, beside the tags it carries, as a move saves.
/// A form showing one of them takes them as saved, every undo step included, as a rename in the list does, so its own
/// edits stay and Save doesn't take them off again.
/// </summary>
public sealed class ProductTagAdding : ObservableState
{
    private readonly IProductTagAddingHost _host;
    private readonly IProductListEditor _editor;

    internal ProductTagAdding(IProductTagAddingHost host, IProductListEditor editor)
    {
        _host = host;
        _editor = editor;
        AddCommand = new ScreenCommand<IReadOnlyList<Product>>(AddAsync);
    }

    /// <summary>Add Tags on the list's menu, for the products picked: <see cref="AddAsync"/>.</summary>
    public ScreenCommand<IReadOnlyList<Product>> AddCommand { get; }

    /// <summary>
    /// Input: what the dialog is for. Output: the ids of the tags picked in it, or null when it's cancelled. The page answers
    /// it with the Add Tags dialog, which offers <see cref="Tags"/> and adds a name typed through <see cref="AddTagAsync"/>.
    /// </summary>
    public Interaction<AddTagsRequest, IReadOnlyList<int>?> PromptForTags { get; } = new();

    /// <summary>Every tag, by name: what the dialog offers.</summary>
    public ObservableCollection<ProductTag> Tags => _host.Tags;

    /// <summary>A name typed into the dialog: the tag of that name in any case, or a new one, added at once.</summary>
    public Task<ProductTag> AddTagAsync(string name) => _host.AddTagAsync(name);

    /// <summary>Asks which tags to add to <paramref name="products"/>, then adds them to each at once.</summary>
    public Task AddAsync(IReadOnlyList<Product> products) => _host.RunSafelyAsync(async () =>
    {
        if (products.Count == 0)
        {
            return;
        }

        var tagIds = await PromptForTags.Handle(RequestFor(products));
        if (tagIds is not { Count: > 0 })
        {
            return;
        }

        int[] productIds = [.. products.Select(p => p.Id)];
        await _editor.AddTagsAsync(productIds, tagIds, CancellationToken.None);

        // A form showing one of them: what's saved, what's typed and every undo step carry them now.
        foreach (var form in _host.FormsHolding(productIds))
        {
            form.Draft.TakeAddedTags(tagIds);
            form.History.RewriteAll(snapshot => snapshot with { TagIds = [.. snapshot.TagIds.Union(tagIds).Order()] });
        }

        await _host.LoadAsync();
        var names = string.Join(", ", tagIds.Select(id => Tags.FirstOrDefault(t => t.Id == id)?.Name).OfType<string>());
        _host.ShowSuccess(products.Count == 1 ? $"Added {names} to {products[0].Name}." : $"Added {names} to {products.Count} products.");
    });

    private static AddTagsRequest RequestFor(IReadOnlyList<Product> products)
    {
        if (products.Count == 1)
        {
            return new AddTagsRequest("Add Tags", $"The tags to add to {products[0].Name}, beside the ones it carries.");
        }

        var named = string.Join(", ", products.Take(3).Select(p => p.Name)) + (products.Count > 3 ? $" and {products.Count - 3} more" : string.Empty);
        return new AddTagsRequest($"Add Tags to {products.Count} Products", $"The tags to add to {named}, beside the ones each carries.");
    }
}
