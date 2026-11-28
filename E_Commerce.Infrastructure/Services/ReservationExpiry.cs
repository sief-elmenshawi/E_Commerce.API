using E_Commerce.Domain.Entities.Orders;
using E_Commerce.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace E_Commerce.Infrastructure.Services;

internal static class ReservationExpiry
{
    /// <summary>Releases one expired reservation. Returns false if a webhook already settled the order.</summary>
    public static async Task<bool> ReleaseAsync(StoreDbContext dbContext, Guid orderId, DateTime cutoff, CancellationToken ct)
    {
        var order = await dbContext.Orders
            .Include(o => o.Item)
            .FirstOrDefaultAsync(o => o.Id == orderId
                && o.Status == OrderStatus.AwaitingPayment
                && o.OrderDate < cutoff, ct);

        if (order is null)
            return false;

        var productIds = order.Item.Select(i => i.Product.ProductId).ToHashSet();
        var products = await dbContext.Products
            .Where(p => productIds.Contains(p.Id))
            .ToListAsync(ct);

        foreach (var item in order.Item)
        {
            var product = products.FirstOrDefault(p => p.Id == item.Product.ProductId);
            if (product is not null)
                product.QuantityInStock += item.Quantity;
        }

        order.Status = OrderStatus.Expired;

        try
        {
            await dbContext.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            // A payment webhook won the race for this order. Nothing was persisted.
            return false;
        }
    }
}
