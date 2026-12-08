using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Changes;

namespace TinapayanMMS.UseCases.Settings;

/// <summary>Settings → Units of Measure (docs/adr/0021).</summary>
public interface IUnitOfMeasureEditor : ILookupTableEditor<UnitOfMeasureDetail>;

/// <summary>Settings → Categories, each with its code format.</summary>
public interface ICategoryEditor : ILookupTableEditor<CategoryDetail>;

/// <summary>Settings → Locations, each with its sublocations (docs/adr/0022). A location is never deleted: it's taken out of use.</summary>
public interface ILocationEditor : ILookupTableEditor<LocationDetail>;

/// <summary>Settings → Stores.</summary>
public interface IStoresSettingsEditor
{
    Task<StoresSettingsDetail> GetAsync(CancellationToken cancellationToken);

    Task SaveAsync(StoresSettingsDetail settings, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IUnitOfMeasureEditor"/>
internal sealed class UnitOfMeasureEditor(IUnitOfWork unitOfWork, IUnitOfMeasureRepository units, ICurrentUser current, IChangeFeed changes)
    : LookupTableEditor<UnitOfMeasureDetail>(unitOfWork, current, changes, ChangeArea.UnitsOfMeasure, "unit"), IUnitOfMeasureEditor
{
    protected override async Task<IReadOnlyList<UnitOfMeasureDetail>> ReadAllAsync(CancellationToken cancellationToken) =>
        [.. (await units.GetAllAsync(cancellationToken)).Select(u => new UnitOfMeasureDetail(u.Id, u.Name, u.Abbreviation))];

    protected override int IdOf(UnitOfMeasureDetail item) => item.Id;

    protected override string NameOf(UnitOfMeasureDetail item) => item.Name;

    protected override UnitOfMeasureDetail Normalize(UnitOfMeasureDetail item) => item with
    {
        Name = TextRules.Required(item.Name, UnitOfMeasure.NameMaxLength, "the unit's name"),
        Abbreviation = TextRules.Required(item.Abbreviation, UnitOfMeasure.AbbreviationMaxLength, "the unit's abbreviation"),
    };

    protected override void EnsureApart(LookupTableChanges<UnitOfMeasureDetail> changes, IReadOnlyList<UnitOfMeasureDetail> stored)
    {
        base.EnsureApart(changes, stored);
        EnsureApart(changes, stored, u => u.Abbreviation, "abbreviated", "an abbreviation");
    }

    protected override Task AddOneAsync(UnitOfMeasureDetail item, CancellationToken cancellationToken) =>
        units.AddAsync(new UnitOfMeasure { Name = item.Name, Abbreviation = item.Abbreviation }, cancellationToken);

    protected override Task UpdateOneAsync(UnitOfMeasureDetail item, CancellationToken cancellationToken) =>
        units.UpdateAsync(new UnitOfMeasure { Id = item.Id, Name = item.Name, Abbreviation = item.Abbreviation }, cancellationToken);

    protected override Task DeleteOneAsync(int id, CancellationToken cancellationToken) => units.DeleteAsync(id, cancellationToken);
}

/// <inheritdoc cref="ICategoryEditor"/>
internal sealed class CategoryEditor(IUnitOfWork unitOfWork, ICategoryRepository categories, ICurrentUser current, IChangeFeed changes)
    : LookupTableEditor<CategoryDetail>(unitOfWork, current, changes, ChangeArea.Categories, "category"), ICategoryEditor
{
    protected override async Task<IReadOnlyList<CategoryDetail>> ReadAllAsync(CancellationToken cancellationToken) =>
        [.. (await categories.GetAllAsync(cancellationToken)).Select(c => new CategoryDetail(c.Id, c.Name, c.CodeFormat))];

    protected override int IdOf(CategoryDetail item) => item.Id;

    protected override string NameOf(CategoryDetail item) => item.Name;

    protected override CategoryDetail Normalize(CategoryDetail item) => item with
    {
        Name = TextRules.Required(item.Name, ItemCategory.NameMaxLength, "the category's name"),
        CodeFormat = CategoryRules.StoredFormat(item.CodeFormat),
    };

    protected override Task AddOneAsync(CategoryDetail item, CancellationToken cancellationToken) =>
        categories.AddAsync(new ItemCategory { Name = item.Name, CodeFormat = item.CodeFormat }, cancellationToken);

    protected override Task UpdateOneAsync(CategoryDetail item, CancellationToken cancellationToken) =>
        categories.UpdateAsync(new ItemCategory { Id = item.Id, Name = item.Name, CodeFormat = item.CodeFormat }, cancellationToken);

    protected override Task DeleteOneAsync(int id, CancellationToken cancellationToken) => categories.DeleteAsync(id, cancellationToken);
}

/// <inheritdoc cref="ILocationEditor"/>
internal sealed class LocationEditor(IUnitOfWork unitOfWork, ILocationRepository locations, IStockReads stock, ICurrentUser current, IChangeFeed changes)
    : LookupTableEditor<LocationDetail>(unitOfWork, current, changes, ChangeArea.Locations, "location"), ILocationEditor
{
    public const string NeverDeletedText = "A location is never deleted, so the stock it held keeps its history: untick Active to take it out of use.";

    protected override async Task<IReadOnlyList<LocationDetail>> ReadAllAsync(CancellationToken cancellationToken) =>
        [.. (await locations.GetAllAsync(cancellationToken)).Select(l => new LocationDetail(l.Id, l.Name, l.IsActive, [.. l.Sublocations.OrderBy(s => s.Id).Select(s => s.Name)]))];

    protected override int IdOf(LocationDetail item) => item.Id;

    protected override string NameOf(LocationDetail item) => item.Name;

    protected override LocationDetail Normalize(LocationDetail item) => item with
    {
        Name = TextRules.Required(item.Name, Location.NameMaxLength, "the location's name"),
        Sublocations = LocationRules.NormalizeSublocations(item.Sublocations),
    };

    protected override Task EnsureCanDeleteAsync(int id, CancellationToken cancellationToken) => throw new BusinessRuleException(NeverDeletedText);

    protected override Task AddOneAsync(LocationDetail item, CancellationToken cancellationToken) => locations.AddAsync(ToEntity(item), cancellationToken);

    protected override async Task UpdateOneAsync(LocationDetail item, CancellationToken cancellationToken)
    {
        if (!item.IsActive && await stock.HoldsStockAsync(item.Id, cancellationToken))
        {
            throw new BusinessRuleException($"{item.Name} holds stock, so it stays in use. Move its stock elsewhere first (Stock Control → Transfers).");
        }

        await locations.UpdateAsync(ToEntity(item), cancellationToken);
    }

    protected override Task DeleteOneAsync(int id, CancellationToken cancellationToken) => locations.DeleteAsync(id, cancellationToken);

    private static Location ToEntity(LocationDetail item) => new()
    {
        Id = item.Id,
        Name = item.Name,
        IsActive = item.IsActive,
        Sublocations = [.. item.Sublocations.Select(name => new Sublocation { LocationId = item.Id, Name = name })],
    };
}

/// <inheritdoc cref="IStoresSettingsEditor"/>
internal sealed class StoresSettingsEditor(IStoresSettingsRepository settings, ICurrentUser current, IChangeFeed changes) : IStoresSettingsEditor
{
    public const int MaxNearExpiryDays = 365;

    public async Task<StoresSettingsDetail> GetAsync(CancellationToken cancellationToken)
    {
        _ = current.User;
        return new((await settings.GetAsync(cancellationToken)).NearExpiryDays);
    }

    public async Task SaveAsync(StoresSettingsDetail detail, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Settings);
        if (detail.NearExpiryDays is < 0 or > MaxNearExpiryDays)
        {
            throw new BusinessRuleException($"Near expiry is from 0 to {MaxNearExpiryDays} days.");
        }

        await settings.SaveAsync(new StoresSettings { NearExpiryDays = detail.NearExpiryDays }, cancellationToken);
        changes.Published(ChangeArea.StoresSettings, StoresSettings.SingletonId);
    }
}
