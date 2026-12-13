using System.Collections.ObjectModel;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.UseCases.Products;

namespace TinapayanRMS.Presentation.Products;

/// <summary>
/// What the Tags dialog is for: its heading, a line naming the products, its button (Add or Remove), and the tags it
/// offers (null for every tag, with a new one typed added; Remove offers those the products carry, and nothing new).
/// </summary>
public sealed record TagsRequest(string Title, string Message, string Action, IReadOnlyList<int>? Offered);

/// <summary>What the list's Add Tags and Remove Tags ask of the Products view (ProductsState).</summary>
internal interface IProductListTagsHost : IScreenPartHost
{
    /// <summary>Every tag, by name: what the dialog offers.</summary>
    ObservableCollection<ProductTag> Tags { get; }

    /// <summary>Which tags each product carries, as last loaded: what Remove Tags offers.</summary>
    ProductTagIndex TagIndex { get; }

    /// <summary>A name typed into the dialog: the tag of that name in any case, or a new one, added at once.</summary>
    Task<ProductTag> AddTagAsync(string name);

    /// <summary>The open forms showing any of <paramref name="productIds"/>.</summary>
    IEnumerable<ProductForm> FormsHolding(IEnumerable<int> productIds);

    /// <summary>Reads the view's lists again, every form kept as it is: the list's tag search and the forms' tags follow.</summary>
    Task LoadAsync();
}

/// <summary>
/// Add Tags and Remove Tags on the Products list's menu (ProductsState.ListTags), for one product or several picked: asks
/// which tags (<see cref="PromptForTags"/>), then adds them to each at once, beside the tags it carries, or takes them off
/// each, as a move saves. A form showing one of them takes the change as saved, every undo step included, as a rename in
/// the list does, so its own edits stay and its Save neither undoes the change nor writes it again.
/// </summary>
public sealed class ProductListTags : ObservableState
{
    private readonly IProductListTagsHost _host;
    private readonly IProductListEditor _editor;

    internal ProductListTags(IProductListTagsHost host, IProductListEditor editor)
    {
        _host = host;
        _editor = editor;
        AddCommand = new ScreenCommand<IReadOnlyList<Product>>(AddAsync);
        RemoveCommand = new ScreenCommand<IReadOnlyList<Product>>(RemoveAsync);
    }

    /// <summary>Add Tags on the list's menu, for the products picked: <see cref="AddAsync"/>.</summary>
    public ScreenCommand<IReadOnlyList<Product>> AddCommand { get; }

    /// <summary>Remove Tags on the list's menu, for the products picked: <see cref="RemoveAsync"/>.</summary>
    public ScreenCommand<IReadOnlyList<Product>> RemoveCommand { get; }

    /// <summary>
    /// Input: what the dialog is for. Output: the ids of the tags picked in it, or null when it's cancelled. The page answers
    /// it with the Tags dialog, which offers <see cref="Tags"/> (or those the request names) and, for Add, adds a name typed
    /// through <see cref="AddTagAsync"/>.
    /// </summary>
    public Interaction<TagsRequest, IReadOnlyList<int>?> PromptForTags { get; } = new();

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

        var tagIds = await PromptForTags.Handle(RequestFor(products, "Add", "to", "beside the ones it carries", "beside the ones each carries", null));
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
        _host.ShowSuccess($"Added {NamesOf(tagIds)} to {Described(products)}.");
    });

    /// <summary>
    /// Asks which of the tags <paramref name="products"/> carry to take off, then takes them off each at once; says so, with
    /// no dialog, when none of them carries a tag.
    /// </summary>
    public Task RemoveAsync(IReadOnlyList<Product> products) => _host.RunSafelyAsync(async () =>
    {
        if (products.Count == 0)
        {
            return;
        }

        int[] carried = [.. products.SelectMany(p => _host.TagIndex.Of(p.Id)).Distinct()];
        if (carried.Length == 0)
        {
            _host.ShowSuccess(products.Count == 1 ? $"{products[0].Name} carries no tags." : "None of them carries a tag.");
            return;
        }

        var tagIds = await PromptForTags.Handle(RequestFor(products, "Remove", "from", "of the ones it carries", "of the ones they carry", carried));
        if (tagIds is not { Count: > 0 })
        {
            return;
        }

        int[] productIds = [.. products.Select(p => p.Id)];
        await _editor.RemoveTagsAsync(productIds, tagIds, CancellationToken.None);

        // A form showing one of them: what's saved, what's typed and every undo step are without them now.
        foreach (var form in _host.FormsHolding(productIds))
        {
            form.Draft.TakeRemovedTags(tagIds);
            form.History.RewriteAll(snapshot => snapshot with { TagIds = [.. snapshot.TagIds.Except(tagIds)] });
        }

        await _host.LoadAsync();
        _host.ShowSuccess($"Removed {NamesOf(tagIds)} from {Described(products)}.");
    });

    private string NamesOf(IEnumerable<int> tagIds) =>
        string.Join(", ", tagIds.Select(id => Tags.FirstOrDefault(t => t.Id == id)?.Name).OfType<string>());

    private static string Described(IReadOnlyList<Product> products) => products.Count == 1 ? products[0].Name : $"{products.Count} products";

    // "Add Tags to 3 Products": "The tags to add to Pandesal, Bibingka and 1 more, beside the ones each carries."
    private static TagsRequest RequestFor(IReadOnlyList<Product> products, string action, string preposition, string oneNote, string manyNote, IReadOnlyList<int>? offered)
    {
        var verb = action.ToLowerInvariant();
        if (products.Count == 1)
        {
            return new TagsRequest($"{action} Tags", $"The tags to {verb} {preposition} {products[0].Name}, {oneNote}.", action, offered);
        }

        var named = string.Join(", ", products.Take(3).Select(p => p.Name)) + (products.Count > 3 ? $" and {products.Count - 3} more" : string.Empty);
        return new TagsRequest($"{action} Tags {(preposition == "to" ? "to" : "from")} {products.Count} Products", $"The tags to {verb} {preposition} {named}, {manyNote}.", action, offered);
    }
}
