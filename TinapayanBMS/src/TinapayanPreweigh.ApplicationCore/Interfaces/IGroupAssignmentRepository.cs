using TinapayanPreweigh.Domain.Entities;
using TinapayanPreweigh.Domain.Enums;

namespace TinapayanPreweigh.ApplicationCore.Interfaces;

/// <summary>Which component group each RMS category, ingredient or mix line goes in.</summary>
public interface IGroupAssignmentRepository
{
    Task<IReadOnlyList<GroupAssignment>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Puts what <paramref name="key"/> names in <paramref name="groupId"/>, replacing its assignment if it has one, or takes
    /// its assignment away when <paramref name="groupId"/> is null.
    /// </summary>
    /// <param name="cachedName">What it's called in RMS now, kept for when RMS no longer has it.</param>
    Task SetAsync(AssignmentKey key, int? groupId, string cachedName, CancellationToken cancellationToken);
}

/// <summary>What an assignment covers: a category, an ingredient, or one ingredient of one mix.</summary>
public sealed record AssignmentKey(AssignmentScope Scope, int? RmsCategoryId, int? RmsIngredientId, int? RmsSubAssemblyId)
{
    public static AssignmentKey ForCategory(int categoryId) => new(AssignmentScope.Category, categoryId, null, null);

    public static AssignmentKey ForIngredient(int ingredientId) => new(AssignmentScope.Ingredient, null, ingredientId, null);

    public static AssignmentKey ForMixLine(int subAssemblyId, int ingredientId) => new(AssignmentScope.MixLine, null, ingredientId, subAssemblyId);
}
