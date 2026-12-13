using System.Collections.ObjectModel;
using DynamicData;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.UseCases.RawMaterials;

namespace TinapayanRMS.Presentation.RawMaterials;

/// <summary>What the Price History tab asks of its screen, on top of what any part of its form asks.</summary>
public interface IRawMaterialPriceLogHost : IFormPartHost
{
    /// <summary>The material whose history shows.</summary>
    RawMaterial? SelectedRawMaterial { get; }

    /// <summary>An entry was deleted: a packaging material with none left may have its base unit changed again.</summary>
    void PricesDeleted();
}

/// <summary>
/// The Raw Materials screen's Price History tab (through RawMaterialForm.PriceLog): a purchased material's price
/// changes, newest first, and Delete for one. The history is only a log, so deleting an entry leaves the material's cost and
/// the form as they are.
/// </summary>
public sealed class RawMaterialPriceLog : ObservableState
{
    private readonly RawMaterialSuppliers _suppliers;

    /// <param name="host">The screen, which asks before an entry is deleted, and follows its base unit lock.</param>
    /// <param name="queries">What the history is read again from, once an entry is deleted.</param>
    /// <param name="editor">What deletes an entry.</param>
    /// <param name="suppliers">The view's suppliers, which name each entry's.</param>
    public RawMaterialPriceLog(IRawMaterialPriceLogHost host, IRawMaterialQueries queries, IRawMaterialEditor editor, RawMaterialSuppliers suppliers)
    {
        _suppliers = suppliers;
        DeleteCommand = new ScreenCommand(
            () => host.RunWithConfirmationAsync("Delete this price history entry? The material's cost stays as it is. This can't be undone.", async () =>
            {
                await editor.DeletePriceHistoryAsync(SelectedEntry!.Entry.Id, CancellationToken.None);

                // The history is only a log, so the cost stays and the form keeps its unsaved edits. Only the history reloads.
                var material = host.SelectedRawMaterial!;
                Show(material, await queries.ReadPriceHistoryAsync(material.Id, CancellationToken.None));
                host.PricesDeleted();
            }),
            () => SelectedEntry is not null);
    }

    /// <summary>The price history, newest first.</summary>
    public ObservableCollection<RawMaterialPriceRow> Entries { get; } = [];

    public RawMaterialPriceRow? SelectedEntry
    {
        get;
        set => RaiseAndSetIfChanged(ref field, value);
    }

    /// <summary>Deletes the entry picked, once it's confirmed.</summary>
    public ScreenCommand DeleteCommand { get; }

    /// <summary><paramref name="material"/>'s price history, newest first, in place of what showed; none for no material.</summary>
    public void Show(RawMaterial? material, IReadOnlyList<RawMaterialPriceHistory> entries)
    {
        Entries.Clear();
        Entries.AddRange(entries.Select(e => new RawMaterialPriceRow(e, material, _suppliers)));
    }
}
