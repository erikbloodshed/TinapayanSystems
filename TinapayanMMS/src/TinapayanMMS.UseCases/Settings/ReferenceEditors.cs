using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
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

/// <summary>
/// Settings → Locations, each with its sublocations and address (docs/adr/0022). Exactly one is the shop's default, and
/// active: where new forms start for a user without their own default, and where imported items are put away. A location
/// nothing uses is deleted with its sublocations; one an item, a form or stock refers to is taken out of use instead, so
/// its history keeps it.
/// </summary>
public interface ILocationEditor : ILookupTableEditor<LocationDetail>;

/// <summary>
/// Settings → Departments (docs/adr/0026): who asks the warehouse for stock. One nothing names is deleted; one a requisition
/// names is taken out of use instead, so its history keeps it.
/// </summary>
public interface IDepartmentEditor : ILookupTableEditor<DepartmentDetail>;

/// <summary>
/// Settings → Taxing Schemes (docs/adr/0042): what a purchase order is taxed at. One nothing names is deleted; one a supplier
/// or an order names is taken out of use instead, so its history keeps it.
/// </summary>
public interface ITaxingSchemeEditor : ILookupTableEditor<TaxingSchemeDetail>;

/// <summary>Settings → Stock and Purchasing.</summary>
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
    public const string OneDefaultText = "Tick Default on one location: it's where new forms start for anyone without their own default.";

    public const string InactiveDefaultText = "The default location must be active. Tick Default on another location first.";

    /// <summary>Why a location something uses can't be deleted.</summary>
    public static string InUseText(string name) => $"{name} is used by an item, a form or stock, so it can't be deleted: untick Active to take it out of use.";

    protected override async Task<IReadOnlyList<LocationDetail>> ReadAllAsync(CancellationToken cancellationToken) =>
        [.. (await locations.GetAllAsync(cancellationToken)).Select(LocationDetails.Of)];

    protected override int IdOf(LocationDetail item) => item.Id;

    protected override string NameOf(LocationDetail item) => item.Name;

    protected override LocationDetail Normalize(LocationDetail item) => item with
    {
        Name = TextRules.Required(item.Name, Location.NameMaxLength, "the location's name"),
        Sublocations = LocationRules.NormalizeSublocations(item.Sublocations),
        Address = TextRules.Optional(item.Address, Location.AddressMaxLength, "the location's address") ?? string.Empty,
    };

    protected override async Task EnsureCanDeleteAsync(int id, CancellationToken cancellationToken)
    {
        if (await locations.IsUsedAsync(id, cancellationToken))
        {
            var name = (await locations.GetAllAsync(cancellationToken)).FirstOrDefault(l => l.Id == id)?.Name ?? "The location";
            throw new BusinessRuleException(InUseText(name));
        }
    }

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

    /// <summary>After the table's changes, in their transaction: exactly one default location, and an active one.</summary>
    protected override async Task EnsureValidAsync(CancellationToken cancellationToken)
    {
        var defaults = (await locations.GetAllAsync(cancellationToken)).Where(l => l.IsDefault).ToList();
        if (defaults.Count != 1)
        {
            throw new BusinessRuleException(OneDefaultText);
        }

        if (!defaults[0].IsActive)
        {
            throw new BusinessRuleException(InactiveDefaultText);
        }
    }

    private static Location ToEntity(LocationDetail item) => new()
    {
        Id = item.Id,
        Name = item.Name,
        Address = item.Address,
        IsActive = item.IsActive,
        IsDefault = item.IsDefault,
        Sublocations = [.. item.Sublocations.Select(name => new Sublocation { LocationId = item.Id, Name = name })],
    };
}

/// <inheritdoc cref="IDepartmentEditor"/>
internal sealed class DepartmentEditor(IUnitOfWork unitOfWork, IDepartmentRepository departments, ICurrentUser current, IChangeFeed changes)
    : LookupTableEditor<DepartmentDetail>(unitOfWork, current, changes, ChangeArea.Departments, "department"), IDepartmentEditor
{
    /// <summary>Why a department a form names can't be deleted.</summary>
    public static string InUseText(string name) => $"{name} is named on a requisition, so it can't be deleted: untick Active to take it out of use.";

    protected override async Task<IReadOnlyList<DepartmentDetail>> ReadAllAsync(CancellationToken cancellationToken) =>
        [.. (await departments.GetAllAsync(cancellationToken)).Select(d => new DepartmentDetail(d.Id, d.Name, d.IsActive))];

    protected override int IdOf(DepartmentDetail item) => item.Id;

    protected override string NameOf(DepartmentDetail item) => item.Name;

    protected override DepartmentDetail Normalize(DepartmentDetail item) => item with
    {
        Name = TextRules.Required(item.Name, Department.NameMaxLength, "the department's name"),
    };

    protected override async Task EnsureCanDeleteAsync(int id, CancellationToken cancellationToken)
    {
        if (await departments.IsUsedAsync(id, cancellationToken))
        {
            var name = (await departments.GetAllAsync(cancellationToken)).FirstOrDefault(d => d.Id == id)?.Name ?? "The department";
            throw new BusinessRuleException(InUseText(name));
        }
    }

    protected override Task AddOneAsync(DepartmentDetail item, CancellationToken cancellationToken) =>
        departments.AddAsync(new Department { Name = item.Name, IsActive = item.IsActive }, cancellationToken);

    protected override Task UpdateOneAsync(DepartmentDetail item, CancellationToken cancellationToken) =>
        departments.UpdateAsync(new Department { Id = item.Id, Name = item.Name, IsActive = item.IsActive }, cancellationToken);

    protected override Task DeleteOneAsync(int id, CancellationToken cancellationToken) => departments.DeleteAsync(id, cancellationToken);
}

/// <inheritdoc cref="ITaxingSchemeEditor"/>
internal sealed class TaxingSchemeEditor(IUnitOfWork unitOfWork, ITaxingSchemeRepository schemes, ICurrentUser current, IChangeFeed changes)
    : LookupTableEditor<TaxingSchemeDetail>(unitOfWork, current, changes, ChangeArea.TaxingSchemes, "taxing scheme"), ITaxingSchemeEditor
{
    public const string RateText = "A taxing scheme's rate is from 0 to 100%.";

    /// <summary>Why a scheme a supplier or an order names can't be deleted.</summary>
    public static string InUseText(string name) => $"{name} is named by a supplier or a purchase order, so it can't be deleted: untick Active to take it out of use.";

    protected override async Task<IReadOnlyList<TaxingSchemeDetail>> ReadAllAsync(CancellationToken cancellationToken) =>
        [.. (await schemes.GetAllAsync(cancellationToken)).Select(TaxingSchemeDetail.Of)];

    protected override int IdOf(TaxingSchemeDetail item) => item.Id;

    protected override string NameOf(TaxingSchemeDetail item) => item.Name;

    protected override TaxingSchemeDetail Normalize(TaxingSchemeDetail item) => item with
    {
        Name = TextRules.Required(item.Name, TaxingScheme.NameMaxLength, "the taxing scheme's name"),
        TaxName = TextRules.Required(item.TaxName, TaxingScheme.TaxNameMaxLength, "the tax's name"),
        Rate = item.Rate is < 0m or > 100m
            ? throw new BusinessRuleException(RateText)
            : Math.Round(item.Rate, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero),
    };

    protected override async Task EnsureCanDeleteAsync(int id, CancellationToken cancellationToken)
    {
        if (await schemes.IsUsedAsync(id, cancellationToken))
        {
            var name = (await schemes.GetAllAsync(cancellationToken)).FirstOrDefault(t => t.Id == id)?.Name ?? "The taxing scheme";
            throw new BusinessRuleException(InUseText(name));
        }
    }

    protected override Task AddOneAsync(TaxingSchemeDetail item, CancellationToken cancellationToken) => schemes.AddAsync(ToEntity(item), cancellationToken);

    protected override Task UpdateOneAsync(TaxingSchemeDetail item, CancellationToken cancellationToken) => schemes.UpdateAsync(ToEntity(item), cancellationToken);

    protected override Task DeleteOneAsync(int id, CancellationToken cancellationToken) => schemes.DeleteAsync(id, cancellationToken);

    private static TaxingScheme ToEntity(TaxingSchemeDetail item) =>
        new() { Id = item.Id, Name = item.Name, TaxName = item.TaxName, Rate = item.Rate, IsActive = item.IsActive };
}

/// <inheritdoc cref="IStoresSettingsEditor"/>
internal sealed class StoresSettingsEditor(IStoresSettingsRepository settings, ICurrentUser current, IChangeFeed changes) : IStoresSettingsEditor
{
    public const int MaxNearExpiryDays = 365;

    public async Task<StoresSettingsDetail> GetAsync(CancellationToken cancellationToken)
    {
        _ = current.User;
        var stored = await settings.GetAsync(cancellationToken);
        return new(stored.NearExpiryDays, ReceivingFields.Of(stored));
    }

    public async Task SaveAsync(StoresSettingsDetail detail, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Settings);
        if (detail.NearExpiryDays is < 0 or > MaxNearExpiryDays)
        {
            throw new BusinessRuleException($"Near expiry is from 0 to {MaxNearExpiryDays} days.");
        }

        var receiving = detail.Receiving ?? throw new BusinessRuleException("Say which fields receiving asks for.");
        await settings.SaveAsync(
            new StoresSettings
            {
                NearExpiryDays = detail.NearExpiryDays,
                ReceivesLot = receiving.Lot,
                ReceivesExpiry = receiving.Expiry,
                ReceivesSublocation = receiving.Sublocation,
                ReceivesTemperature = receiving.Temperature,
            },
            cancellationToken);
        changes.Published(ChangeArea.StoresSettings, StoresSettings.SingletonId);
    }
}
