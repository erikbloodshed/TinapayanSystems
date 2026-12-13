using Microsoft.EntityFrameworkCore;
using Serilog;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Testing.Screens;
using TinapayanRMS.ApplicationCore.Validators;
using TinapayanRMS.Infrastructure;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Presentation.SubRecipes;
using TinapayanRMS.Tests.Common.Fixtures;
using TinapayanRMS.UseCases.SubRecipes;

namespace TinapayanRMS.Presentation.Tests.Fixtures;

/// <summary>A Sub-Recipes view over the real use cases and repositories, on a test's database, as the app builds it.</summary>
internal static class SubRecipesViews
{
    /// <param name="recipeImpact">What a Save of a recipe products link is checked with; none, and nothing is asked about.</param>
    public static SubRecipesState Create(
        IDbContextFactory<TinapayanRMSDbContext> factory,
        IUnitOfWork unitOfWork,
        IViewStateStore? viewStateStore = null,
        SharedRecipeImpact? recipeImpact = null) =>
        new(
            new SubRecipeQueries(
                unitOfWork,
                new SubRecipeRepository(factory),
                new SubRecipeLineRepository(factory),
                new SubRecipeRoleRepository(factory),
                new RawMaterialRepository(factory),
                new RawMaterialCategoryRepository(factory),
                new UnitOfMeasureRepository(factory)),
            new SubRecipeEditor(new SubRecipeRepository(factory), new SubRecipeValidator(), VersionRecorders.CreateSaves(factory, unitOfWork), recipeImpact),
            new SubRecipeRoleEditor(new SubRecipeRoleRepository(factory), new SubRecipeRoleValidator(), unitOfWork),
            viewStateStore ?? new InMemoryViewStateStore(),
            new LoggerConfiguration().CreateLogger());
}
