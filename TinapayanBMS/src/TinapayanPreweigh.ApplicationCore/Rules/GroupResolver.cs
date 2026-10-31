using TinapayanPreweigh.Domain.Entities;
using TinapayanPreweigh.Domain.Enums;

namespace TinapayanPreweigh.ApplicationCore.Rules;

/// <summary>One ingredient to weigh, in grams: per batch on a mix, or in all for a made ingredient.</summary>
/// <param name="CategoryId">Its RMS ingredient category, which its group can come from.</param>
public sealed record WeighLine(int IngredientId, string Ingredient, int? CategoryId, decimal Grams);

/// <summary>The group a line goes in, and which assignment put it there; both null when nothing did (Unassigned).</summary>
public readonly record struct ResolvedGroup(int? GroupId, AssignmentScope? From);

/// <summary>A mix's lines in one component group, in the mix's order; Group is null for the lines in none.</summary>
public sealed record GroupedLines(ComponentGroup? Group, IReadOnlyList<WeighLine> Lines);

/// <summary>
/// Which component group each of a mix's ingredients is weighed into. An ingredient goes where its line's own assignment
/// in that mix says, else where its ingredient's says, else where its category's says; with none it's Unassigned, which
/// the worksheet flags and won't record (PackRules.PacksFor).
/// </summary>
public sealed class GroupResolver
{
    private readonly Dictionary<(int SubAssemblyId, int IngredientId), int> _mixLines = [];
    private readonly Dictionary<int, int> _ingredients = [];
    private readonly Dictionary<int, int> _categories = [];

    public GroupResolver(IEnumerable<GroupAssignment> assignments)
    {
        foreach (var a in assignments)
        {
            switch (a.Scope)
            {
                case AssignmentScope.MixLine when a is { RmsSubAssemblyId: { } mix, RmsIngredientId: { } ingredient }:
                    _mixLines[(mix, ingredient)] = a.GroupId;
                    break;
                case AssignmentScope.Ingredient when a.RmsIngredientId is { } ingredient:
                    _ingredients[ingredient] = a.GroupId;
                    break;
                case AssignmentScope.Category when a.RmsCategoryId is { } category:
                    _categories[category] = a.GroupId;
                    break;
            }
        }
    }

    /// <param name="subAssemblyId">The mix the line is in; null for a line with no mix of its own.</param>
    public ResolvedGroup Resolve(int? subAssemblyId, int ingredientId, int? categoryId)
    {
        if (subAssemblyId is { } mix && _mixLines.TryGetValue((mix, ingredientId), out var byLine))
        {
            return new(byLine, AssignmentScope.MixLine);
        }

        if (_ingredients.TryGetValue(ingredientId, out var byIngredient))
        {
            return new(byIngredient, AssignmentScope.Ingredient);
        }

        return categoryId is { } category && _categories.TryGetValue(category, out var byCategory)
            ? new(byCategory, AssignmentScope.Category)
            : default;
    }

    /// <summary>
    /// <paramref name="lines"/> split by group, the groups in their order (SortOrder, then name) and the Unassigned lines
    /// last; a group with no lines isn't listed. Each group's lines keep the mix's order.
    /// </summary>
    public IReadOnlyList<GroupedLines> Split(int? subAssemblyId, IReadOnlyList<WeighLine> lines, IReadOnlyCollection<ComponentGroup> groups)
    {
        var byId = groups.ToDictionary(g => g.Id);
        return
        [
            .. lines
                .GroupBy(l => Resolve(subAssemblyId, l.IngredientId, l.CategoryId).GroupId is { } id && byId.TryGetValue(id, out var group) ? group : null)
                .OrderBy(g => g.Key is null)
                .ThenBy(g => g.Key?.SortOrder)
                .ThenBy(g => g.Key?.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(g => new GroupedLines(g.Key, [.. g])),
        ];
    }
}
