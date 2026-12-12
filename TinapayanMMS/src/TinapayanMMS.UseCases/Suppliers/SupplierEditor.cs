using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Changes;

namespace TinapayanMMS.UseCases.Suppliers;

/// <summary>A supplier as the Suppliers screen lists and edits it; registered for VAT or not (docs/adr/0027).</summary>
public sealed record SupplierDetail(
    int Id, string Name, string? ContactPerson, string? Phone, string? Email, string? Address, string? Tin, string? Terms,
    int? LeadTimeDays, string? Remarks, bool IsActive, DateTime? UpdatedAt, bool IsVatRegistered = false);

/// <summary>A supplier's Save: a new one has Id 0; <paramref name="OpenedSavedAt"/> is SavedVersionRules'.</summary>
public sealed record SupplierSaveRequest(SupplierDetail Supplier, DateTime? OpenedSavedAt);

/// <summary>The Suppliers screen (docs/plan/PLAN.md, Reference data): the suppliers, read by anyone with Suppliers' View, saved with Edit.</summary>
public interface ISupplierEditor
{
    Task<IReadOnlyList<SupplierDetail>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Adds or saves a supplier; its id.</summary>
    Task<int> SaveAsync(SupplierSaveRequest request, CancellationToken cancellationToken);
}

/// <inheritdoc cref="ISupplierEditor"/>
internal sealed class SupplierEditor(IUnitOfWork unitOfWork, ISupplierRepository suppliers, ICurrentUser current, IChangeFeed changes) : ISupplierEditor
{
    public async Task<IReadOnlyList<SupplierDetail>> ListAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Suppliers);
        return [.. (await suppliers.ListAsync(cancellationToken)).Select(Detail)];
    }

    public async Task<int> SaveAsync(SupplierSaveRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Suppliers);
        var given = request.Supplier;
        var supplier = new Supplier
        {
            Id = given.Id,
            Name = given.Name,
            ContactPerson = given.ContactPerson,
            Phone = given.Phone,
            Email = given.Email,
            Address = given.Address,
            Tin = given.Tin,
            Terms = given.Terms,
            LeadTimeDays = given.LeadTimeDays,
            Remarks = given.Remarks,
            IsVatRegistered = given.IsVatRegistered,
            IsActive = given.IsActive,
        };
        SupplierRules.Normalize(supplier);
        var id = await unitOfWork.RunAsync(
            async () =>
            {
                if (supplier.Id != 0)
                {
                    var stored = await suppliers.FindAsync(supplier.Id, cancellationToken)
                        ?? throw new BusinessRuleException("That supplier isn't there any more.");
                    SavedVersionRules.EnsureNotSavedSince(stored.Name, stored.UpdatedAt, request.OpenedSavedAt);
                }

                if (await suppliers.FindByNameAsync(supplier.Name, cancellationToken) is { } named && named.Id != supplier.Id)
                {
                    throw new BusinessRuleException($"There's already a supplier named {named.Name}.");
                }

                return await suppliers.SaveAsync(supplier, cancellationToken);
            },
            cancellationToken);
        changes.Published(ChangeArea.Suppliers, id);
        return id;
    }

    private static SupplierDetail Detail(Supplier s) =>
        new(s.Id, s.Name, s.ContactPerson, s.Phone, s.Email, s.Address, s.Tin, s.Terms, s.LeadTimeDays, s.Remarks, s.IsActive, s.UpdatedAt, s.IsVatRegistered);
}
