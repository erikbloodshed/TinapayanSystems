using Microsoft.EntityFrameworkCore;
using Serilog;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Testing.Screens;
using TinapayanRMS.ApplicationCore.Validators;
using TinapayanRMS.Infrastructure;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Infrastructure.Services;
using TinapayanRMS.Presentation.Products;
using TinapayanRMS.Tests.Common.Fixtures;
using TinapayanRMS.UseCases.Products;

namespace TinapayanRMS.Presentation.Tests.Fixtures;

/// <summary>A Products view over the real use cases and repositories, on a test's database, as the app builds it.</summary>
internal static class ProductsViews
{
    public static ProductsState Create(
        IDbContextFactory<TinapayanRMSDbContext> factory,
        IUnitOfWork unitOfWork,
        IViewStateStore? viewStateStore = null) =>
        new(
            new ProductQueries(
                unitOfWork,
                new ProductRepository(factory),
                new ProductCategoryRepository(factory),
                new ProductTagRepository(factory),
                new ProductFolderRepository(factory),
                new ProductVersionRepository(factory),
                new RawMaterialRepository(factory),
                new RawMaterialCategoryRepository(factory),
                new SubRecipeRepository(factory),
                new SubRecipeLineRepository(factory),
                new SubRecipeRoleRepository(factory),
                new CostingDefaultsRepository(factory),
                new PackagingLinkRepository(factory),
                new PackagingLineRepository(factory),
                new UnitOfMeasureRepository(factory),
                VersionRecorders.CreateReader(factory, unitOfWork)),
            new ProductEditor(
                new ProductRepository(factory),
                new ProductVersionRepository(factory),
                new ProductCloner(factory),
                VersionRecorders.CreateSaves(factory, unitOfWork),
                new ProductValidator(),
                new CostingParametersValidator(),
                new ProductTagEditor(new ProductTagRepository(factory), new ProductTagValidator(), unitOfWork),
                new ProductTagRepository(factory),
                unitOfWork),
            new ProductListEditor(new ProductRepository(factory), new ProductFolderRepository(factory), new ProductTagRepository(factory), unitOfWork),
            new ProductCategoryEditor(new ProductCategoryRepository(factory), new ProductCategoryValidator(), unitOfWork),
            viewStateStore ?? new InMemoryViewStateStore(),
            new LoggerConfiguration().CreateLogger());
}
