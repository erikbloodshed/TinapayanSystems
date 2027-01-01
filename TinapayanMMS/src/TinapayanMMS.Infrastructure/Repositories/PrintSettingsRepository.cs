using Microsoft.EntityFrameworkCore;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Infrastructure.Services;

namespace TinapayanMMS.Infrastructure.Repositories;

/// <summary>Settings → Printing's one row, checked as it's kept (PrintRules.EnsureValid).</summary>
public sealed class PrintSettingsRepository(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory) : IPrintSettingsRepository
{
    public async Task<PrintSettings> GetAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.PrintSettings.AsNoTracking().SingleOrDefaultAsync(cancellationToken) ?? new PrintSettings();
    }

    public async Task SetAsync(PrintSettings settings, CancellationToken cancellationToken)
    {
        // Checked as it's kept: a name of spaces is no name, and a long one is measured without them.
        var tidied = new PrintSettings
        {
            PaperSize = settings.PaperSize, Orientation = settings.Orientation, Margins = settings.Margins, TypeSize = settings.TypeSize,
            BusinessName = PrintRules.Tidy(settings.BusinessName), BusinessAddress = PrintRules.Tidy(settings.BusinessAddress),
            FooterNote = PrintRules.Tidy(settings.FooterNote), Logo = settings.Logo, LogoContentType = settings.LogoContentType,
        };
        PrintRules.EnsureValid(tidied);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        if (await dbContext.PrintSettings.AnyAsync(cancellationToken))
        {
            dbContext.PrintSettings.Update(tidied);
        }
        else
        {
            dbContext.PrintSettings.Add(tidied);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
