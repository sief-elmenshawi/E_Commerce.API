using E_Commerce.Domain.Entities.Orders;
using E_Commerce.Domain.Entities.Products;
using E_Commerce.Infrastructure.Data;
using E_Commerce.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace E_Commerce.Tests.Services;

public class ReservationExpiryTests
{
    private static StoreDbContext CreateContext()
        => new(new DbContextOptionsBuilder<StoreDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static Order CreateOrder(int itemId, int productId, int quantity, DateTime orderDate, OrderStatus status)
        => new()
        {
            Id = Guid.NewGuid(),
            BuyerEmail = "buyer@example.com",
            OrderDate = orderDate,
            Status = status,
            SubTotal = quantity * 10m,
            Item =
            [
                new OrderItem
                {
                    Id = itemId,
                    Price = 10m,
                    Quantity = quantity,
                    Product = new ProductItemOrdered { ProductId = productId, ProductName = "Shirt", PictureUrl = "shirt.jpg" }
                }
            ]
        };

    [Fact]
    public async Task ReleaseAsync_ExpiredOrder_RestoresStockAndMarksExpired()
    {
        await using var db = CreateContext();
        var cutoff = DateTime.UtcNow.AddMinutes(-30);

        var expiredProduct = new Product { Id = 1, Name = "Shirt", Description = "Shirt", PictureUrl = "shirt.jpg", Price = 10m, QuantityInStock = 3 };
        var freshProduct = new Product { Id = 2, Name = "Jeans", Description = "Jeans", PictureUrl = "jeans.jpg", Price = 10m, QuantityInStock = 5 };
        var expiredOrder = CreateOrder(1, 1, 2, cutoff.AddDays(-1), OrderStatus.AwaitingPayment);
        var freshOrder = CreateOrder(2, 2, 1, DateTime.UtcNow, OrderStatus.AwaitingPayment);

        db.Products.AddRange(expiredProduct, freshProduct);
        db.Orders.AddRange(expiredOrder, freshOrder);
        await db.SaveChangesAsync();

        var released = await ReservationExpiry.ReleaseAsync(db, expiredOrder.Id, cutoff, default);

        Assert.True(released);
        Assert.Equal(5, expiredProduct.QuantityInStock);
        Assert.Equal(OrderStatus.Expired, expiredOrder.Status);

        // Unrelated reservations in the same batch are untouched.
        Assert.Equal(5, freshProduct.QuantityInStock);
        Assert.Equal(OrderStatus.AwaitingPayment, freshOrder.Status);
    }

    [Fact]
    public async Task ReleaseAsync_AlreadyPaidOrder_DoesNotRestoreStock()
    {
        await using var db = CreateContext();
        var cutoff = DateTime.UtcNow.AddMinutes(-30);

        var product = new Product { Id = 1, Name = "Shirt", Description = "Shirt", PictureUrl = "shirt.jpg", Price = 10m, QuantityInStock = 3 };
        var paidOrder = CreateOrder(1, 1, 2, cutoff.AddDays(-1), OrderStatus.PaymentReceived);

        db.Products.Add(product);
        db.Orders.Add(paidOrder);
        await db.SaveChangesAsync();

        var released = await ReservationExpiry.ReleaseAsync(db, paidOrder.Id, cutoff, default);

        Assert.False(released);
        Assert.Equal(3, product.QuantityInStock);
        Assert.Equal(OrderStatus.PaymentReceived, paidOrder.Status);
    }
}
