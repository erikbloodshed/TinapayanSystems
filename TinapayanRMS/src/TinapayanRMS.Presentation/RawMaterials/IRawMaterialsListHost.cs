using System.Collections.ObjectModel;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Presentation.Trees;

namespace TinapayanRMS.Presentation.RawMaterials;

/// <summary>
/// What the Raw Materials list asks of its view, on top of what any record view's list asks: the form showing, and what the
/// list's actions do to the forms holding the materials they act on.
/// </summary>
public interface IRawMaterialsListHost : IRecordListHost
{
    /// <summary>Every material, by name, as the view binds them.</summary>
    ReadOnlyObservableCollection<RawMaterial> RawMaterials { get; }

    /// <summary>Every category, by name, as the view binds them: the list's folders.</summary>
    ReadOnlyObservableCollection<RawMaterialCategory> Categories { get; }

    /// <summary>The material the form showing is about; null for a new one, or with no tab open.</summary>
    RawMaterial? SelectedRawMaterial { get; }

    /// <summary>The category the form showing's material is in, which a new one's row is filed under.</summary>
    RawMaterialCategory? EditingCategory { get; }

    /// <summary>Reads the view's lists again (its LoadCommand), keeping every form and what's typed into it.</summary>
    Task LoadAsync();

    /// <summary>A material's row picked in the list: it shows in its tab, or the preview tab.</summary>
    void Pick(RawMaterial material);

    /// <summary>A material's row double-clicked in the list: it shows in a tab that stays, not the preview tab.</summary>
    void KeepOpen(RawMaterial material);

    /// <summary>A fresh form for a new material of <paramref name="type"/>, in <paramref name="categoryId"/>, made or purchased as <paramref name="source"/> says, in the preview tab.</summary>
    void StartNew(RawMaterialType type, int? categoryId, RawMaterialSource source);

    /// <summary>
    /// A new made ingredient for the Made category <paramref name="categoryId"/>: its recipe is written first, as a new
    /// sub-assembly on the Sub-Assemblies screen, whose Save then asks for the made ingredient (RawMaterialsState.NewMadeIngredientRequests).
    /// </summary>
    void StartMadeIngredientFromRecipe(int categoryId);

    /// <summary>A fresh form for a copy of <paramref name="material"/>: its type, category and base unit, named "… Copy", in the preview tab.</summary>
    void StartCopyOf(RawMaterial material);

    /// <summary>Deletes the material once it's confirmed, as a form's Delete does.</summary>
    Task DeleteAsync(RawMaterial material);

    /// <summary>The name typed into the new material's row goes into the form showing, as typed there: one undo step.</summary>
    void NameNew(string name);

    /// <summary>The new material's row went with Esc: the name its form was given goes too, as no edit of the user's.</summary>
    void ClearNewName();

    /// <summary>The material <paramref name="id"/> was renamed in the list, saved: a form holding it, and its undo steps, take the name as given.</summary>
    void Renamed(int id, string name);

    /// <summary>Materials were moved to another category, saved: the forms holding them, and their undo steps, take it as given.</summary>
    void Moved(IReadOnlyList<RawMaterialMove> moves);

    /// <summary>A category was deleted: every form's undo steps forget it, so none puts back a category there's no longer any of.</summary>
    void CategoryDeleted(int categoryId);
}
