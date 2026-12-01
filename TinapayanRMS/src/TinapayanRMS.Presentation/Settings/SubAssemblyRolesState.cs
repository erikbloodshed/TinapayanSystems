using TinapayanRMS.Domain.Entities;
using TinapayanRMS.UseCases.Settings;
using TinapayanRMS.UseCases.SubAssemblies;
using ILogger = Serilog.ILogger;

namespace TinapayanRMS.Presentation.Settings;

/// <summary>
/// Settings' Roles tab: the sections a product's recipe is split into (Dough, Filling, …), in their order, which of them
/// are product-owned (a section made in a product stays that product's own), and which can go into another section (a
/// sponge on the dough's lines), as a table typed straight into (LookupTableState). A row is dragged into its place, and
/// Save writes the order with the rest; a new role goes where its row is. Save asks first when it turns a role
/// product-owned or back, saying how many sub-assemblies move.
/// </summary>
public sealed class SubAssemblyRolesState : LookupTableState<SubAssemblyRoleRow, SubAssemblyRole>
{
    private readonly ISubAssemblyRoleEditor _roleEditor;

    public SubAssemblyRolesState(ISubAssemblyRoleEditor roleEditor, ILogger logger)
        : base(roleEditor, logger) => _roleEditor = roleEditor;

    protected override string SavedText => "Roles saved.";

    protected override bool KeepsOrder => true;

    // The Packaging role holds the packaging sets: its deletion would refuse the whole Save.
    protected override bool CanRemove(SubAssemblyRoleRow row) => !row.IsPackaging;

    protected override SubAssemblyRoleRow CreateRow() => new();

    protected override IEnumerable<SubAssemblyRoleRow> InOrder(IEnumerable<SubAssemblyRoleRow> rows) =>
        rows.OrderBy(row => row.SortOrder).ThenBy(row => row.Name, StringComparer.CurrentCulture);

    protected override string DeleteQuestion(IReadOnlyList<string> names) => names.Count == 1
        ? $"Delete the {names[0]} role? This can't be undone."
        : $"Delete the {Listed(names)} roles? This can't be undone.";

    /// <summary>
    /// Turning Product-owned on or off moves sub-assemblies between products and the Sub-Assemblies screen, which turning
    /// it round again doesn't quite undo (merged add-ins stay merged), so Save asks first, for each role it turns, and
    /// about any it deletes.
    /// </summary>
    protected override async Task<string?> QuestionBeforeSaveAsync(LookupTableChanges<SubAssemblyRole> changes, IReadOnlyList<string> removed)
    {
        List<string> questions = [];
        foreach (var role in changes.Updated)
        {
            if (Rows.FirstOrDefault(row => row.Id == role.Id)?.Stored is { } stored && stored.IsProductOwned != role.IsProductOwned)
            {
                var count = await _roleEditor.CountOwnershipChangesAsync(role.Id, role.IsProductOwned, CancellationToken.None);
                questions.Add(OwnershipChangeMessage(role, count));
            }
        }

        if (removed.Count > 0)
        {
            questions.Add(DeleteQuestion(removed));
        }

        return questions.Count == 0 ? null : string.Join(" ", questions);
    }

    /// <summary>What Save asks before turning a role product-owned, or back, saying how many sub-assemblies it moves.</summary>
    public static string OwnershipChangeMessage(SubAssemblyRole role, int count)
    {
        var them = count == 1 ? "1 sub-assembly" : $"{count} sub-assemblies";
        if (role.IsProductOwned)
        {
            return count == 0
                ? $"Make {role.Name} product-owned? New {role.Name} sections made in a product will stay that product's own. No sub-assembly on the Sub-Assemblies screen is used by just one product, so none moves."
                : $"Make {role.Name} product-owned? {them} on the Sub-Assemblies screen used by just one product will become that product's own: edited in its recipe, gone from the Sub-Assemblies screen, and copied rather than linked by other products. Any add-ins on them are merged into their lines. Ones used by several products stay where they are.";
        }

        return count == 0
            ? $"Stop making {role.Name} product-owned? New {role.Name} sections will be kept on the Sub-Assemblies screen and linked. No product owns one now, so none moves."
            : $"Stop making {role.Name} product-owned? The {them} products own in it will move to the Sub-Assemblies screen, still used by the same products, which will link them. Add-ins merged into their lines stay merged.";
    }
}
