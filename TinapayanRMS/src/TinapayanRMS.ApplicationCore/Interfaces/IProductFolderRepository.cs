using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.ApplicationCore.Interfaces;

/// <summary>
/// A folder of the Products list put somewhere else: the folder it goes inside, or null for the top of the list.
/// </summary>
public sealed record ProductFolderMove(int FolderId, int? ParentId);

/// <summary>
/// The Products list's folders (ProductFolder), which hold products and other folders as a file explorer's do. A folder's
/// name is unique among the folders beside it, whatever its case (ProductFolderRules).
/// </summary>
public interface IProductFolderRepository
{
    /// <summary>Every folder, by name.</summary>
    Task<IReadOnlyList<ProductFolder>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Adds the folder, its name trimmed, inside its parent or at the top of the list, and gives it its id. Refused if
    /// the name is taken beside it or the parent doesn't exist.
    /// </summary>
    Task AddAsync(ProductFolder folder, CancellationToken cancellationToken);

    /// <summary>Renames the folder and nothing else. Refused if the name is taken beside it.</summary>
    Task RenameAsync(int id, string name, CancellationToken cancellationToken);

    /// <summary>
    /// Puts the folder, with all it holds, inside another folder or at the top of the list. The products in it stay as they
    /// are. Refused if it would go inside itself, the name is taken there, or the folder to go in is gone.
    /// </summary>
    Task MoveAsync(ProductFolderMove move, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes the folder and nothing in it: its products (deleted ones too) and folders go up into the folder it was in,
    /// or to the top of the list. Refused, with nothing changed, if a folder in it has a name taken there.
    /// </summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken);
}
