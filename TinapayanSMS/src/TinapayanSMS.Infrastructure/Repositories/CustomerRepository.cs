using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Rules;
using TinapayanSMS.ApplicationCore.Interfaces;
using TinapayanSMS.ApplicationCore.Rules;
using TinapayanSMS.Domain.Entities;

namespace TinapayanSMS.Infrastructure.Repositories;

/// <summary>
/// The customers and their prices. A save over a version saved since the form opened it is refused by PostgreSQL itself:
/// the opened version is made the row's original xmin, so the write finds no row (SavedVersionRules), as TinapayanBMS's
/// records are. A customer's prices are written with it, replacing what was saved.
/// </summary>
public sealed class CustomerRepository(IDbContextFactory<TinapayanSMSDbContext> dbContextFactory) : ICustomerRepository
{
    private const string GoneText = "That customer no longer exists. It may have been deleted on another computer.";

    public async Task<IReadOnlyList<Customer>> GetAllAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.Customers.AsNoTracking().OrderBy(c => c.Name).ToListAsync(cancellationToken);
    }

    public async Task<Customer?> GetAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.Customers.AsNoTracking().Include(c => c.Prices).SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyList<CustomerPrice>> GetPricesAsync(int customerId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.CustomerPrices.AsNoTracking().Where(p => p.CustomerId == customerId).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CustomerPrice>> GetAllPricesAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.CustomerPrices.AsNoTracking().ToListAsync(cancellationToken);
    }

    public async Task<int> SaveAsync(Customer customer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(customer);
        Tidy(customer);
        CustomerRules.EnsureValid(customer);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var storedName = customer.Name;
        Customer saved;
        if (customer.Id == 0)
        {
            saved = new Customer();
            dbContext.Customers.Add(saved);
        }
        else
        {
            saved = await dbContext.Customers.Include(c => c.Prices).SingleOrDefaultAsync(c => c.Id == customer.Id, cancellationToken)
                ?? throw new BusinessRuleException(GoneText);
            dbContext.Entry(saved).Property(c => c.Version).OriginalValue = customer.Version;
            storedName = saved.Name;
            dbContext.CustomerPrices.RemoveRange(saved.Prices);
            saved.Prices.Clear();
        }

        Copy(customer, saved);
        saved.Prices.AddRange(customer.Prices.Select(p => new CustomerPrice { ProductId = p.ProductId, Price = p.Price }));
        await SaveOrRefuseAsync(dbContext, storedName, customer, cancellationToken);
        return saved.Id;
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var customer = await dbContext.Customers.SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (customer is null)
        {
            return;
        }

        var orders = await dbContext.SalesOrders.CountAsync(o => o.CustomerId == id, cancellationToken);
        if (orders > 0)
        {
            throw new BusinessRuleException(
                $"{customer.Name} has {(orders == 1 ? "an order" : $"{orders} orders")}, so they stay. Clear Active instead, and they are no longer offered for new orders.");
        }

        dbContext.Customers.Remove(customer);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static void Copy(Customer from, Customer to)
    {
        to.Code = from.Code;
        to.Name = from.Name;
        to.Kind = from.Kind;
        to.Tin = from.Tin;
        to.BusinessStyle = from.BusinessStyle;
        to.Address = from.Address;
        to.ContactPerson = from.ContactPerson;
        to.Phone = from.Phone;
        to.Email = from.Email;
        to.VatTreatment = from.VatTreatment;
        to.WithholdingTaxPercent = from.WithholdingTaxPercent;
        to.PaymentTermsDays = from.PaymentTermsDays;
        to.CreditLimit = from.CreditLimit;
        to.ScPwdKind = from.ScPwdKind;
        to.ScPwdIdNumber = from.ScPwdKind is null ? null : from.ScPwdIdNumber;
        to.IsActive = from.IsActive;
        to.Notes = from.Notes;
    }

    /// <summary>Spaces off each end, and a box left blank as none.</summary>
    private static void Tidy(Customer customer)
    {
        customer.Code = customer.Code.Trim();
        customer.Name = customer.Name.Trim();
        customer.Tin = Text.Tidy(customer.Tin);
        customer.BusinessStyle = Text.Tidy(customer.BusinessStyle);
        customer.Address = Text.Tidy(customer.Address);
        customer.ContactPerson = Text.Tidy(customer.ContactPerson);
        customer.Phone = Text.Tidy(customer.Phone);
        customer.Email = Text.Tidy(customer.Email);
        customer.ScPwdIdNumber = Text.Tidy(customer.ScPwdIdNumber);
        customer.Notes = Text.Tidy(customer.Notes);
    }

    private static async Task SaveOrRefuseAsync(TinapayanSMSDbContext dbContext, string name, Customer customer, CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw SavedVersionRules.SavedSince(name, ex);
        }
        catch (DbUpdateException ex) when (UniqueViolations.IndexOf(ex) is { } index)
        {
            throw new BusinessRuleException(
                index.Contains("code", StringComparison.Ordinal)
                    ? $"Another customer has the code {customer.Code}. Give this one a code of its own."
                    : $"There is a customer named {customer.Name} already. Give this one a name of its own.",
                ex);
        }
    }
}
