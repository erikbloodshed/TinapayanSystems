using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.Infrastructure.Repositories;

/// <summary>
/// The Order Register. A save over a version saved since the form opened it is refused by PostgreSQL itself, as a group's
/// is. An acceptance is checked again as it's written, under a lock every acceptance takes, so two PCs accepting orders
/// for the same day can't together go over what the business can make.
/// </summary>
public sealed class ProductionOrderRepository(IDbContextFactory<TinapayanBMSDbContext> dbContextFactory) : IProductionOrderRepository
{
    private const string GoneText = "That order no longer exists. It may have been deleted on another computer.";

    /// <summary>The advisory lock every acceptance takes for its transaction ("ACPT").</summary>
    private const long AcceptanceLock = 0x41435054;

    private static readonly OrderStatus[] CountedStatuses = [OrderStatus.Accepted, OrderStatus.Released];

    public async Task<IReadOnlyList<OrderSummary>> GetSummariesAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await SummariesAsync(dbContext.ProductionOrders, cancellationToken);
    }

    /// <summary><paramref name="query"/>'s orders as the lists show them, by needed date then time.</summary>
    internal static async Task<IReadOnlyList<OrderSummary>> SummariesAsync(IQueryable<ProductionOrder> query, CancellationToken cancellationToken)
    {
        var orders = await query.AsNoTracking()
            .Select(o => new
            {
                o.Id, o.Kind, StoreName = o.Store!.Name, o.OrderNumber, o.CustomerName, o.NeededOn, o.NeededAt, o.Status, o.Version,
                Lines = o.Lines.OrderBy(l => l.SortOrder).Select(l => new { l.ProductId, l.ProductName, l.Quantity }).ToList(),
            })
            .OrderBy(o => o.NeededOn).ThenBy(o => o.NeededAt).ThenBy(o => o.Id)
            .ToListAsync(cancellationToken);
        return
        [
            .. orders.Select(o => new OrderSummary(
                o.Id, o.Kind, o.StoreName, o.OrderNumber, o.CustomerName, o.NeededOn, o.NeededAt, o.Status,
                o.Lines.Sum(l => l.Quantity), string.Join(", ", o.Lines.Select(l => l.ProductName).Distinct()), [.. o.Lines.Select(l => l.ProductId).Distinct()], o.Version)),
        ];
    }

    public async Task<ProductionOrder?> GetAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var order = await dbContext.ProductionOrders.AsNoTracking().Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == id, cancellationToken);
        order?.Lines.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
        return order;
    }

    public async Task<OrderCheckData> GetCheckDataAsync(ProductionOrder order, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await CheckDataAsync(dbContext, order, cancellationToken);
    }

    public async Task<int> SaveAsync(ProductionOrder order, CancellationToken cancellationToken)
    {
        ProductionOrderRules.EnsureValid(order);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        ProductionOrder saved;
        OrderStatus wasStatus;
        if (order.Id == 0)
        {
            if (order.Status != OrderStatus.Received)
            {
                throw new BusinessRuleException("A new order starts as received, and goes through the checks.");
            }

            wasStatus = OrderStatus.Received;
            saved = new ProductionOrder();
            dbContext.ProductionOrders.Add(saved);
            CopyEditable(order, saved);
        }
        else
        {
            saved = await dbContext.ProductionOrders.Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == order.Id, cancellationToken)
                ?? throw new BusinessRuleException(GoneText);
            dbContext.Entry(saved).Property(o => o.Version).OriginalValue = order.Version;
            wasStatus = saved.Status;
            OrderStatusRules.EnsureCanMove(wasStatus, order.Status);
            if (OrderStatusRules.CanEdit(wasStatus))
            {
                dbContext.ProductionOrderLines.RemoveRange(saved.Lines);
                saved.Lines.Clear();
                CopyEditable(order, saved);
            }
            else if (EditableDiffers(saved, order))
            {
                throw new BusinessRuleException(
                    $"Order {saved.OrderNumber} is {OrderStatusRules.Describe(wasStatus)}, so its store, dates and products cannot change. A change now is a new order: use Change.");
            }
        }

        saved.Status = order.Status;
        saved.AlternativeOffered = order.AlternativeOffered;
        saved.NotAcceptedReason = order.NotAcceptedReason;
        saved.AcceptedAt = order.AcceptedAt;
        saved.ClosedAt = order.ClosedAt;
        saved.QaDecision = order.QaDecision;
        saved.QaConditions = order.QaConditions;
        saved.QaDecidedBy = order.QaDecidedBy;
        saved.Notes = order.Notes;
        dbContext.Entry(saved).Property(o => o.Notes).IsModified = true;

        // QA's decision is QA's, signed by someone who holds the role (section 2).
        if (order.QaDecision != QaDecision.None && OrderStatusRules.CanEdit(wasStatus))
        {
            StaffRules.EnsureSigns(
                await dbContext.Staff.AsNoTracking().ToListAsync(cancellationToken), order.QaDecidedBy, StaffRoles.QualityAssurance, "decided for QA");
        }

        if (order.Status == OrderStatus.Accepted && wasStatus != OrderStatus.Accepted && wasStatus != OrderStatus.Released)
        {
            await AcceptAsync(dbContext, order, cancellationToken);
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw SavedVersionRules.SavedSince($"order {order.OrderNumber}", ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            var store = await dbContext.Stores.AsNoTracking().Where(s => s.Id == order.StoreId).Select(s => s.Name).SingleOrDefaultAsync(cancellationToken);
            throw new BusinessRuleException($"{store ?? "That store"} has an order numbered {order.OrderNumber} already.", ex);
        }

        await transaction.CommitAsync(cancellationToken);
        return saved.Id;
    }

    /// <summary>The accepted orders needed on <paramref name="day"/> that no plan but <paramref name="planId"/> is made from, with their lines.</summary>
    internal static async Task<IReadOnlyList<ProductionOrder>> ForScheduleAsync(TinapayanBMSDbContext dbContext, DateOnly day, int planId, CancellationToken cancellationToken)
    {
        var orders = await dbContext.ProductionOrders.AsNoTracking()
            .Include(o => o.Lines)
            .Include(o => o.Store)
            .Where(o => o.NeededOn == day && o.Status == OrderStatus.Accepted
                && !dbContext.SavedPlanOrders.Any(p => p.ProductionOrderId == o.Id && p.SavedPlanId != planId))
            .OrderBy(o => o.NeededAt).ThenBy(o => o.OrderNumber)
            .ToListAsync(cancellationToken);
        foreach (var order in orders)
        {
            order.Lines.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
        }

        return orders;
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var order = await dbContext.ProductionOrders.SingleOrDefaultAsync(o => o.Id == id, cancellationToken);
        if (order is null)
        {
            return;
        }

        if (!OrderStatusRules.CanEdit(order.Status))
        {
            throw new BusinessRuleException(
                $"Order {order.OrderNumber} is {OrderStatusRules.Describe(order.Status)}, so it stays in the register.");
        }

        dbContext.ProductionOrders.Remove(order);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Checks the order again as it's accepted (controls C1 and C2), and replaces the order it changes.</summary>
    private static async Task AcceptAsync(TinapayanBMSDbContext dbContext, ProductionOrder order, CancellationToken cancellationToken)
    {
        await dbContext.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({AcceptanceLock})", cancellationToken);
        var data = await CheckDataAsync(dbContext, order, cancellationToken);
        OrderStatusRules.EnsureCanAccept(OrderCheckRules.Check(order, data));

        if (order.ChangeOfOrderId is { } changedId
            && await dbContext.ProductionOrders.SingleOrDefaultAsync(o => o.Id == changedId, cancellationToken) is { } changed)
        {
            OrderStatusRules.EnsureCanMove(changed.Status, OrderStatus.Replaced);

            // An approved schedule is fixed: the change waits until the schedule is revised (SOP-PRD-001, section 8).
            var approved = await dbContext.SavedPlanOrders.AsNoTracking()
                .Where(p => p.ProductionOrderId == changedId)
                .Join(dbContext.SavedPlans, p => p.SavedPlanId, plan => plan.Id, (_, plan) => plan)
                .Where(plan => plan.ApprovedAt != null)
                .Select(plan => plan.ScheduleNumber)
                .FirstOrDefaultAsync(cancellationToken);
            if (approved is not null)
            {
                throw new BusinessRuleException(
                    $"Order {changed.OrderNumber} is on the approved schedule {approved}. Revise the schedule before the change is accepted, then take the change into it.");
            }

            changed.Status = OrderStatus.Replaced;
            changed.ClosedAt = order.AcceptedAt;
        }
    }

    private static async Task<OrderCheckData> CheckDataAsync(TinapayanBMSDbContext dbContext, ProductionOrder order, CancellationToken cancellationToken)
    {
        var products = await dbContext.RecipeProducts.AsNoTracking()
            .Where(p => p.Stage == RmsStages.Production)
            .ToDictionaryAsync(p => p.Id, p => p.Name, cancellationToken);
        var rules = await dbContext.ProductRules.AsNoTracking().ToDictionaryAsync(r => r.RmsProductId, cancellationToken);
        var accepted = await dbContext.ProductionOrders.AsNoTracking()
            .Where(o => o.NeededOn == order.NeededOn && CountedStatuses.Contains(o.Status) && o.Id != order.Id && o.Id != order.ChangeOfOrderId)
            .SelectMany(o => o.Lines)
            .GroupBy(l => l.ProductId)
            .Select(g => new { ProductId = g.Key, Quantity = g.Sum(l => l.Quantity) })
            .ToDictionaryAsync(g => g.ProductId, g => g.Quantity, cancellationToken);
        var settings = await dbContext.OrderSettings.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        return new OrderCheckData(products, rules, accepted, settings?.CutOffTime);
    }

    private static void CopyEditable(ProductionOrder from, ProductionOrder to)
    {
        to.Kind = from.Kind;
        to.StoreId = from.StoreId;
        to.OrderNumber = from.OrderNumber;
        to.CustomerName = from.Kind == OrderKind.SalesOrder ? from.CustomerName : null;
        to.ReceivedAt = from.ReceivedAt;
        to.NeededOn = from.NeededOn;
        to.NeededAt = from.NeededAt;
        to.Fulfillment = from.Fulfillment;
        to.ChangeOfOrderId = from.ChangeOfOrderId;
        to.StandingOrderId = from.StandingOrderId;
        var sortOrder = 0;
        foreach (var line in from.Lines)
        {
            to.Lines.Add(new ProductionOrderLine { SortOrder = ++sortOrder, ProductId = line.ProductId, ProductName = line.ProductName, Quantity = line.Quantity });
        }
    }

    private static bool EditableDiffers(ProductionOrder saved, ProductionOrder order) =>
        saved.Kind != order.Kind
        || saved.StoreId != order.StoreId
        || !string.Equals(saved.OrderNumber, order.OrderNumber, StringComparison.Ordinal)
        || !string.Equals(saved.CustomerName, order.Kind == OrderKind.SalesOrder ? order.CustomerName : null, StringComparison.Ordinal)
        || saved.NeededOn != order.NeededOn
        || saved.NeededAt != order.NeededAt
        || saved.Fulfillment != order.Fulfillment
        || !saved.Lines.OrderBy(l => l.SortOrder).Select(l => (l.ProductId, l.Quantity))
            .SequenceEqual(order.Lines.Select(l => (l.ProductId, l.Quantity)));
}
