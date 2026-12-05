using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.ApplicationCore.Interfaces;

/// <summary>The roles and the kits, each in its order, as a recipe's screen reads them together (ISubRecipeRoleRepository.GetRolesAndKitsAsync).</summary>
public sealed record RecipeLookups(IReadOnlyList<SubRecipeRole> Roles, IReadOnlyList<Kit> Kits);
