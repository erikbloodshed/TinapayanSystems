using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Rules;
using TinapayanSMS.ApplicationCore.Interfaces;
using TinapayanSMS.ApplicationCore.Rules;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;

namespace TinapayanSMS.Infrastructure.Repositories;

/// <summary>
/// The sales orders. Each save is one transaction: the order checked and its figures worked out (SalesOrderRules), a new
/// one's number taken from form_series under the row's lock, so numbers run with no gaps across PCs, as TinapayanBMS's
/// forms' do. A save over a version saved since the form opened it is refused by PostgreSQL itself (its xmin). Every save
/// stamps ChangedAt, which the Sales Order API's changes since a moment go by.
/// </summary>
public sealed class SalesOrderRepository(IDbContextFactory<TinapayanSMSDbContext> dbContextFactory, TimeProvider clock) : ISalesOrderRepository
{
    private const string GoneText = "That order no longer exists. It may have been deleted on another computer.";

    public async Task<IReadOnlyList<SalesOrderSummary>> GetSummariesAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.SalesOrders.AsNoTracking()
            .OrderByDescending(o => o.OrderDate).ThenByDescending(o => o.Number)
            .Select(o => new SalesOrderSummary(o.Id, o.Number, o.OrderDate, o.NeededOn, o.NeededAt, o.CustomerName, o.Status, o.Totals.TotalAmount, o.Version))
            .ToListAsync(cancellationToken);
    }

    public async Task<SalesOrder?> GetAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return Sorted(await dbContext.SalesOrders.AsNoTracking().Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == id, cancellationToken));
    }

    public async Task<SalesOrder?> GetByNumberAsync(string number, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(number);
        var wanted = number.Trim();
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return Sorted(await dbContext.SalesOrders.AsNoTracking().Include(o => o.Lines).SingleOrDefaultAsync(o => o.Number == wanted, cancellationToken));
    }

    public async Task<IReadOnlyList<SalesOrder>> GetMadeBetweenAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var orders = await dbContext.SalesOrders.AsNoTracking().Include(o => o.Lines)
            .Where(o => o.OrderDate >= from && o.OrderDate <= to
                && (o.Status == SalesOrderStatus.Confirmed || o.Status == SalesOrderStatus.Completed))
            .OrderBy(o => o.OrderDate).ThenBy(o => o.Number)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
        orders.ForEach(o => Sorted(o));
        return orders;
    }

    public async Task<IReadOnlyList<SalesOrder>> GetNeededBetweenAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var orders = await dbContext.SalesOrders.AsNoTracking().Include(o => o.Lines)
            .Where(o => o.NeededOn >= from && o.NeededOn <= to
                && (o.Status == SalesOrderStatus.Confirmed || o.Status == SalesOrderStatus.Completed))
            .OrderBy(o => o.NeededOn).ThenBy(o => o.NeededAt).ThenBy(o => o.Number)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
        orders.ForEach(o => Sorted(o));
        return orders;
    }

    // One query, orders and lines together, so a page the Sales Order API gives is read as of one moment.
    public async Task<IReadOnlyList<SalesOrder>> GetChangedSinceAsync(DateTime? since, int limit, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var orders = await dbContext.SalesOrders.AsNoTracking().Include(o => o.Lines)
            .Where(o => o.Status != SalesOrderStatus.Draft && (since == null || o.ChangedAt > since))
            .OrderBy(o => o.ChangedAt).ThenBy(o => o.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);
        orders.ForEach(o => Sorted(o));
        return orders;
    }

    public async Task<int> SaveAsync(SalesOrder order, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(order);
        Tidy(order);
        SalesOrderRules.EnsureValid(order);
        SalesOrderRules.WorkOut(order);

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var now = Now();
        SalesOrder saved;
        SalesOrderStatus was;
        if (order.Id == 0)
        {
            if (order.Status is not (SalesOrderStatus.Draft or SalesOrderStatus.Confirmed))
            {
                throw new BusinessRuleException("A new order is saved as a draft, or confirmed.");
            }

            was = SalesOrderStatus.Draft;
            saved = new SalesOrder { CreatedAt = now };
            dbContext.SalesOrders.Add(saved);
            await TakeCustomerAsync(dbContext, order, cancellationToken);
            CopyEditable(order, saved);
        }
        else
        {
            saved = await dbContext.SalesOrders.Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == order.Id, cancellationToken)
                ?? throw new BusinessRuleException(GoneText);
            dbContext.Entry(saved).Property(o => o.Version).OriginalValue = order.Version;
            was = saved.Status;
            SalesOrderStatusRules.EnsureCanMove(was, order.Status);
            if (SalesOrderStatusRules.CanEdit(was))
            {
                dbContext.SalesOrderLines.RemoveRange(saved.Lines);
                saved.Lines.Clear();
                await TakeCustomerAsync(dbContext, order, cancellationToken);
                CopyEditable(order, saved);
            }
            else if (EditableDiffers(saved, order))
            {
                throw new BusinessRuleException(
                    $"Order {saved.Number} is {SalesOrderStatusRules.Describe(was)}, so its customer, dates, products and figures cannot change. "
                    + "A change now is a new order: cancel this one, then make another.");
            }
        }

        saved.Status = order.Status;
        if (saved.Number is null && saved.Status != SalesOrderStatus.Draft)
        {
            // Taken as the order leaves Draft, in this transaction, so a draft deleted takes no number with it.
            saved.Number = await TakeNumberAsync(dbContext, FormNumbers.SalesOrders, saved.OrderDate.Year, cancellationToken);
        }

        saved.Notes = order.Notes;
        saved.ChangedAt = ChangeStamp();
        if (order.Status != was)
        {
            Stamp(saved, order, now);
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw SavedVersionRules.SavedSince(saved.Number is { } number ? $"order {number}" : $"the draft for {saved.CustomerName}", ex);
        }

        await transaction.CommitAsync(cancellationToken);
        return saved.Id;
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var order = await dbContext.SalesOrders.SingleOrDefaultAsync(o => o.Id == id, cancellationToken);
        if (order is null)
        {
            return;
        }

        if (order.Status != SalesOrderStatus.Draft)
        {
            throw new BusinessRuleException(
                $"Order {order.Number} is {SalesOrderStatusRules.Describe(order.Status)}, so it stays on record. Cancel it instead, with the reason.");
        }

        dbContext.SalesOrders.Remove(order);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>The next number of <paramref name="series"/> for <paramref name="year"/>, its row locked until the transaction ends.</summary>
    internal static async Task<string> TakeNumberAsync(TinapayanSMSDbContext dbContext, string series, int year, CancellationToken cancellationToken)
    {
        // A year's first number makes its row; a second PC making it at the same moment waits on the key, then finds it.
        await dbContext.Database.ExecuteSqlAsync(
            $"INSERT INTO form_series (series, year, next) VALUES ({series}, {year}, 1) ON CONFLICT DO NOTHING",
            cancellationToken);
        var row = await dbContext.FormSeries
            .FromSql($"SELECT * FROM form_series WHERE series = {series} AND year = {year} FOR UPDATE")
            .SingleAsync(cancellationToken);
        var number = row.Next;
        row.Next++;
        return FormNumbers.Of(series, year, number);
    }

    /// <summary>
    /// The customer's name, TIN and address as they are now, kept with a draft as it's saved: the order keeps them once it's
    /// confirmed, whatever becomes of the customer, as an invoice would.
    /// </summary>
    private static async Task TakeCustomerAsync(TinapayanSMSDbContext dbContext, SalesOrder order, CancellationToken cancellationToken)
    {
        var customer = await dbContext.Customers.AsNoTracking().SingleOrDefaultAsync(c => c.Id == order.CustomerId, cancellationToken)
            ?? throw new BusinessRuleException("The order's customer no longer exists: it may have been deleted on another computer. Select the customer again.");
        order.CustomerName = customer.Name;
        order.CustomerTin = customer.Tin;
        order.CustomerAddress = customer.Address;
    }

    /// <summary>When the order moved, and why it was cancelled.</summary>
    private static void Stamp(SalesOrder saved, SalesOrder order, DateTime now)
    {
        switch (order.Status)
        {
            case SalesOrderStatus.Confirmed:
                saved.ConfirmedAt = now;
                break;
            case SalesOrderStatus.Completed:
                saved.CompletedAt = now;
                break;
            case SalesOrderStatus.Cancelled:
                saved.CancelledAt = now;
                saved.CancelReason = order.CancelReason;
                break;
            default:
                break;
        }
    }

    /// <summary>What only a draft can change: its customer, dates, terms, rates, card and lines, with the figures they make.</summary>
    private static void CopyEditable(SalesOrder from, SalesOrder to)
    {
        to.OrderDate = from.OrderDate;
        to.NeededOn = from.NeededOn;
        to.NeededAt = from.NeededAt;
        to.Fulfillment = from.Fulfillment;
        to.DeliveryAddress = from.Fulfillment == Fulfillment.Delivery ? from.DeliveryAddress : null;
        to.CustomerId = from.CustomerId;
        to.CustomerName = from.CustomerName;
        to.CustomerTin = from.CustomerTin;
        to.CustomerAddress = from.CustomerAddress;
        to.CustomerReference = from.CustomerReference;
        to.VatTreatment = from.VatTreatment;
        to.VatPercent = from.VatPercent;
        to.ScPwdDiscountPercent = from.ScPwdDiscountPercent;
        to.WithholdingTaxPercent = from.WithholdingTaxPercent;
        to.OrderDiscountPercent = from.OrderDiscountPercent;
        var hasScPwd = from.Lines.Any(l => l.IsScPwd);
        to.ScPwdKind = hasScPwd ? from.ScPwdKind : null;
        to.ScPwdName = hasScPwd ? from.ScPwdName : null;
        to.ScPwdIdNumber = hasScPwd ? from.ScPwdIdNumber : null;
        to.PaymentTermsDays = from.PaymentTermsDays;
        to.Totals = from.Totals;
        var sortOrder = 0;
        to.Lines.AddRange(from.Lines.Select(l => new SalesOrderLine
        {
            SortOrder = ++sortOrder,
            ProductId = l.ProductId,
            ProductCode = l.ProductCode,
            ProductName = l.ProductName,
            Unit = l.Unit,
            RmsProductId = l.RmsProductId,
            IsVatable = l.IsVatable,
            Quantity = l.Quantity,
            UnitPrice = l.UnitPrice,
            DiscountPercent = l.DiscountPercent,
            IsScPwd = l.IsScPwd,
            Amount = l.Amount,
        }));
    }

    /// <summary>A save of a confirmed or later order that would change what only a draft can.</summary>
    private static bool EditableDiffers(SalesOrder saved, SalesOrder order) =>
        saved.CustomerId != order.CustomerId
        || saved.NeededOn != order.NeededOn
        || saved.NeededAt != order.NeededAt
        || saved.Fulfillment != order.Fulfillment
        || saved.Lines.Count != order.Lines.Count
        || saved.Totals.TotalAmount != order.Totals.TotalAmount;

    private static void Tidy(SalesOrder order)
    {
        order.DeliveryAddress = Text.Tidy(order.DeliveryAddress);
        order.CustomerReference = Text.Tidy(order.CustomerReference);
        order.ScPwdName = Text.Tidy(order.ScPwdName);
        order.ScPwdIdNumber = Text.Tidy(order.ScPwdIdNumber);
        order.Notes = Text.Tidy(order.Notes);
        order.CancelReason = Text.Tidy(order.CancelReason);
    }

    private static SalesOrder? Sorted(SalesOrder? order)
    {
        order?.Lines.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
        return order;
    }

    /// <summary>The business's local time to the second, as every time is kept.</summary>
    private DateTime Now()
    {
        var now = clock.GetLocalNow().DateTime;
        return new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, now.Second, DateTimeKind.Unspecified);
    }

    /// <summary>
    /// The business's local time to the microsecond, PostgreSQL's own precision, so a time read back compares equal to the one
    /// written: when an order was last saved, which the Sales Order API's clients ask for changes after.
    /// </summary>
    private DateTime ChangeStamp()
    {
        var now = clock.GetLocalNow().DateTime;
        return new DateTime(now.Ticks - (now.Ticks % 10), DateTimeKind.Unspecified);
    }
}
