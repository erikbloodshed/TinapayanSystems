using Microsoft.EntityFrameworkCore;
using TinapayanSMS.ApplicationCore.Interfaces;
using TinapayanSMS.ApplicationCore.Rules;
using TinapayanSMS.Domain.Entities;

namespace TinapayanSMS.Infrastructure.Repositories;

/// <summary>How printouts are laid out (Settings → Printing): one row, read by EF Core where TinapayanRMS reads it with Dapper.</summary>
public sealed class PrintSettingsRepository(IDbContextFactory<TinapayanSMSDbContext> dbContextFactory) : IPrintSettingsRepository
{
    public async Task<PrintSettings> GetAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.PrintSettings.AsNoTracking().SingleOrDefaultAsync(s => s.Id == PrintSettings.SingletonId, cancellationToken)
            ?? new PrintSettings();
    }

    public async Task SetAsync(PrintSettings settings, CancellationToken cancellationToken)
    {
        // Checked as it's kept: a name of spaces is no name, and a long one is measured without them.
        PrintRules.EnsureValid(new PrintSettings
        {
            PaperSize = settings.PaperSize, Orientation = settings.Orientation, Margins = settings.Margins, TypeSize = settings.TypeSize,
            BusinessName = PrintRules.Tidy(settings.BusinessName), BusinessAddress = PrintRules.Tidy(settings.BusinessAddress),
            FooterNote = PrintRules.Tidy(settings.FooterNote), Logo = settings.Logo, LogoContentType = settings.LogoContentType,
        });

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var existing = await dbContext.PrintSettings.FirstOrDefaultAsync(s => s.Id == PrintSettings.SingletonId, cancellationToken);
        if (existing is null)
        {
            existing = new PrintSettings();
            dbContext.PrintSettings.Add(existing);
        }

        existing.PaperSize = settings.PaperSize;
        existing.Orientation = settings.Orientation;
        existing.Margins = settings.Margins;
        existing.BusinessName = PrintRules.Tidy(settings.BusinessName);
        existing.BusinessAddress = PrintRules.Tidy(settings.BusinessAddress);
        existing.FooterNote = PrintRules.Tidy(settings.FooterNote);
        existing.Logo = settings.Logo;
        existing.LogoContentType = settings.LogoContentType;
        existing.TypeSize = settings.TypeSize;

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
