using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Tinapayan.Shared.Core.Rules;
using TinapayanSMS.ApplicationCore.Interfaces;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.SalesOrderApi.Contracts;

namespace TinapayanSMS.SalesOrderApi.Endpoints;

/// <summary>
/// What TinapayanBMS reads: the API itself, the orders changed since it last asked (never a draft: an order is Production's
/// once it's confirmed), one order by its number, and the products.
/// </summary>
public static class SalesOrderEndpoints
{
    public const int ApiVersion = 1;

    /// <summary>
    /// TinapayanSMS's version this build is, as Build-Installer stamps it (-p:Version=1.0.&lt;commits&gt;), without the commit
    /// the build appends: 1.0.0 from source.
    /// </summary>
    public static string AppVersion { get; } =
        (typeof(SalesOrderEndpoints).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "1.0.0").Split('+')[0];

    /// <summary>The most orders one page holds, and how many a page holds when the client doesn't say.</summary>
    public const int MaxLimit = 500;

    public const int DefaultLimit = 200;

    public static void Map(RouteGroupBuilder api)
    {
        // Reads something, so an answer means the database is there as well as this server.
        api.MapGet("/status", async (ISalesSettingsRepository settings, CancellationToken cancellationToken) =>
        {
            await settings.GetAsync(cancellationToken);
            return new ApiStatus("TinapayanSMS", ApiVersion, AppVersion);
        });

        // since: the NextSince of the page before, as it came; none for every order. Orders saved in the same instant on two
        // PCs can commit out of order, so a client asks again from a little before its last NextSince and takes an order it
        // already has as the newer copy (by its Number): a page never says an order is gone, only how it stands now.
        api.MapGet("/sales-orders", async (DateTime? since, int? limit, ISalesOrderRepository orders, CancellationToken cancellationToken) =>
        {
            var take = limit ?? DefaultLimit;
            if (take is < 1 or > MaxLimit)
            {
                throw new BusinessRuleException($"Request 1 to {MaxLimit} orders at a time.");
            }

            var page = await orders.GetChangedSinceAsync(since, take + 1, cancellationToken);
            var shown = page.Take(take).Select(InfoOf).ToList();
            return new SalesOrderPage(shown, shown.Count > 0 ? shown[^1].ChangedAt : since, page.Count > take);
        });

        api.MapGet("/sales-orders/{number}", async (string number, ISalesOrderRepository orders, CancellationToken cancellationToken) =>
            await orders.GetByNumberAsync(number, cancellationToken) is { Status: not Domain.Enums.SalesOrderStatus.Draft } order
                ? Results.Ok(InfoOf(order))
                : Results.NotFound(new ApiError($"There is no sales order {number} confirmed in TinapayanSMS.")));

        api.MapGet("/products", async (IProductRepository products, CancellationToken cancellationToken) =>
            (await products.GetAllAsync(cancellationToken))
                .Select(p => new ProductInfo(p.Id, p.Code, p.Name, p.Category, p.Unit, p.RmsProductId, p.IsActive))
                .ToList());
    }

    private static SalesOrderInfo InfoOf(SalesOrder order) => new(
        order.Id,
        order.Number ?? string.Empty, // never a draft, the one kind with no number
        order.Status.ToString(),
        order.OrderDate,
        order.NeededOn,
        order.NeededAt,
        order.Fulfillment.ToString(),
        order.DeliveryAddress,
        order.CustomerId,
        order.CustomerName,
        order.CustomerReference,
        order.Notes,
        order.Totals.TotalAmount,
        order.ConfirmedAt,
        order.CompletedAt,
        order.CancelledAt,
        order.CancelReason,
        order.ChangedAt,
        [.. order.Lines.Select(l => new SalesOrderLineInfo(l.ProductId, l.ProductCode, l.ProductName, l.Unit, l.RmsProductId, l.Quantity))]);
}
