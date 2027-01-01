using TinapayanRMS.Domain.Entities;
using TinapayanRMS.UseCases.Settings;
using TinapayanRMS.UseCases.SubRecipes;
using ILogger = Serilog.ILogger;

namespace TinapayanRMS.Presentation.Settings;

/// <summary>
/// Settings' Recipe Roles page: the sections a product's recipe is split into (Dough, Filling, …), in their order, which of them
/// are product-owned (a section made in a product stays that product's own), and which can go into another section (a
/// sponge on the dough's lines), as a table typed straight into (LookupTableState). A row is dragged into its place, and
/// Save writes the order with the rest; a new role goes where its row is. Save asks first when it turns a role
/// product-owned or back, saying how many sub-recipes move.
/// </summary>
public sealed class SubRecipeRolesState : LookupTableState<SubRecipeRoleRow, SubRecipeRole>
{
    private readonly ISubRecipeRoleEditor _roleEditor;

    public SubRecipeRolesState(ISubRecipeRoleEditor roleEditor, ILogger logger)
        : base(roleEditor, logger) => _roleEditor = roleEditor;

    protected override string SavedText => "Roles saved.";

    protected override bool KeepsOrder => true;

    // The Packaging role holds the packaging sets: its deletion would refuse the whole Save.
    protected override bool CanRemove(SubRecipeRoleRow row) => !row.IsPackaging;

    protected override SubRecipeRoleRow CreateRow() => new();

    protected override IEnumerable<SubRecipeRoleRow> InOrder(IEnumerable<SubRecipeRoleRow> rows) =>
        rows.OrderBy(row => row.SortOrder).ThenBy(row => row.Name, StringComparer.CurrentCulture);

    protected override string DeleteQuestion(IReadOnlyList<string> names) => names.Count == 1
        ? $"Delete the {names[0]} role? This cannot be undone."
        : $"Delete the {Listed(names)} roles? This cannot be undone.";

    /// <summary>
    /// Turning Product-owned on or off moves sub-recipes between products and the Sub-Recipes screen, which turning
    /// it round again doesn't quite undo (merged add-ins stay merged), so Save asks first, for each role it turns, and
    /// about any it deletes.
    /// </summary>
    protected override async Task<string?> QuestionBeforeSaveAsync(LookupTableChanges<SubRecipeRole> changes, IReadOnlyList<string> removed)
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

    /// <summary>What Save asks before turning a role product-owned, or back, saying how many sub-recipes it moves.</summary>
    public static string OwnershipChangeMessage(SubRecipeRole role, int count)
    {
        var them = count == 1 ? "1 sub-recipe" : $"{count} sub-recipes";
        if (role.IsProductOwned)
        {
            return count == 0
                ? $"Make {role.Name} product-owned? New {role.Name} sections stay with their product. No sub-recipes move."
                : $"Make {role.Name} product-owned? {them} used by only one product will move from Sub-Recipes into that product, add-ins merged. Other products can copy them, not link them.";
        }

        return count == 0
            ? $"Stop making {role.Name} product-owned? New {role.Name} sections go to Sub-Recipes and are linked. No sub-recipes move."
            : $"Stop making {role.Name} product-owned? {them} owned by products will move to Sub-Recipes and be linked. Merged add-ins stay merged.";
    }
}
