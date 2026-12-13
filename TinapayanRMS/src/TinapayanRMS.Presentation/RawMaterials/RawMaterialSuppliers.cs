using System.Collections.ObjectModel;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.UseCases.RawMaterials;

namespace TinapayanRMS.Presentation.RawMaterials;

/// <summary>
/// The suppliers every Raw Materials form's prices pick from (Settings → Suppliers), kept by the view (RawMaterialsState),
/// so a supplier added from one tab's Supplier cell is listed on every tab at once. Read with the view's load, which a
/// supplier renamed in Settings comes back with. A name typed into a Supplier cell that isn't a supplier yet is asked about
/// (<see cref="PromptForNew"/>) and added here, as the view's work, which runs as the form showing's (RecordViewState):
/// what goes wrong, and the word that it was added, show on the tab whose cell it was typed into.
/// </summary>
public sealed class RawMaterialSuppliers
{
    private readonly ISupplierEditor _editor;
    private readonly IScreenPartHost _view;

    /// <param name="editor">What adds a supplier named in a Supplier cell, and reads the list back.</param>
    /// <param name="view">The view, which the add runs as, and shows its outcome through.</param>
    public RawMaterialSuppliers(ISupplierEditor editor, IScreenPartHost view)
    {
        _editor = editor;
        _view = view;
    }

    /// <summary>Every supplier, by name: the Supplier cells' choices.</summary>
    public ObservableCollection<Supplier> Options { get; } = [];

    /// <summary>Asks whether to add a name typed into a Supplier cell, starting with it: the name to add, or null if cancelled.</summary>
    public Interaction<string, string?> PromptForNew { get; } = new();

    /// <summary>The supplier <paramref name="id"/>'s name; null for none, or one no longer listed.</summary>
    public string? NameOf(int? id) => id is { } key ? Options.FirstOrDefault(s => s.Id == key)?.Name : null;

    /// <summary>The supplier <paramref name="id"/>, as listed; null for none, or one no longer listed.</summary>
    public Supplier? Find(int? id) => id is { } key ? Options.FirstOrDefault(s => s.Id == key) : null;

    /// <summary>The suppliers as read, in place of the list's: each one unchanged kept as it was.</summary>
    internal void Show(IReadOnlyList<Supplier> suppliers) => Options.MergeFrom([.. suppliers.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)], s => s.Id);

    /// <summary>
    /// Saves a supplier named <paramref name="name"/> and lists it: the supplier as listed. A refusal throws. Nothing is read
    /// back, so a supplier saved is never reported as not added; the next load reads the list afresh.
    /// </summary>
    internal async Task<Supplier?> AddAsync(string name)
    {
        var added = await _editor.AddAsync(name, CancellationToken.None);
        Show([.. Options.Where(s => s.Id != added.Id), added]);
        return Find(added.Id);
    }

    internal Task RunSafelyAsync(Func<Task> action) => _view.RunSafelyAsync(action);

    internal void Added(string message) => _view.ShowSuccess(message);

    internal void ShowFailure(Exception exception) => _view.ShowFailure(exception);
}
