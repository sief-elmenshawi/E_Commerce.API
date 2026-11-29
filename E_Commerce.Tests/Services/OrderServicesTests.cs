using AutoMapper;
using E_Commerce.Application.DTOs.Authentications;
using E_Commerce.Application.DTOs.Orders;
using E_Commerce.Application.Services;
using E_Commerce.Domain.Common;
using E_Commerce.Domain.Contracts;
using E_Commerce.Domain.Entities.Baskets;
using E_Commerce.Domain.Entities.Orders;
using E_Commerce.Domain.Entities.Products;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace E_Commerce.Tests.Services;

public class OrderServicesTests
{
    private static readonly OrderDto Request = new()
    {
        BasketId = "basket-1",
        DeliveryMethodId = 1,
        ShippingAddress = new AddressDto
        {
            City = "Cairo",
            Street = "Main",
            Country = "Egypt",
            FirstName = "A",
            LastName = "B"
        }
    };

    private static OrderServices CreateService(
        Mock<IUnitOfWork> uow,
        Mock<IBasketRepository> basketRepo,
        Mock<IMapper> mapper)
        => new(mapper.Object, uow.Object, basketRepo.Object);

    [Fact]
    public async Task CreateOrderAsync_ReservesStockAndMarksOrderAwaitingPayment()
    {
        var product = new Product { Id = 1, Name = "Shirt", PictureUrl = "shirt.jpg", Price = 10m, QuantityInStock = 5 };
        var basket = new CustomerBasket
        {
            Id = "basket-1",
            Items = [new BasketItem { Id = 1, ProductName = "Shirt", PictureUrl = "shirt.jpg", Price = 10m, Quantity = 2 }]
        };

        var basketRepo = new Mock<IBasketRepository>();
        basketRepo.Setup(r => r.GetBasketAsync("basket-1", It.IsAny<CancellationToken>())).ReturnsAsync(basket);

        var productRepo = new Mock<IGenericRepository<Product, int>>();
        productRepo.Setup(r => r.GetAllAsync(It.IsAny<ISpecifications<Product, int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { product });

        var deliveryRepo = new Mock<IGenericRepository<DeliveryMethod, int>>();
        deliveryRepo.Setup(r => r.GetByIdAsync(1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DeliveryMethod { Id = 1, Cost = 5m, Description = "Standard" });

        Order? savedOrder = null;
        var orderRepo = new Mock<IGenericRepository<Order, Guid>>();
        orderRepo.Setup(r => r.Add(It.IsAny<Order>())).Callback<Order>(o => savedOrder = o);

        using var cts = new CancellationTokenSource();
        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.GetRepository<Product, int>()).Returns(productRepo.Object);
        uow.Setup(u => u.GetRepository<DeliveryMethod, int>()).Returns(deliveryRepo.Object);
        uow.Setup(u => u.GetRepository<Order, Guid>()).Returns(orderRepo.Object);
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(2);

        var mapper = new Mock<IMapper>();
        mapper.Setup(m => m.Map<OrderAddress>(It.IsAny<AddressDto>()))
            .Returns(new OrderAddress { City = "Cairo", Street = "Main", Country = "Egypt", FirstName = "A", LastName = "B" });
        mapper.Setup(m => m.Map<OrderToReturnDto>(It.IsAny<Order>())).Returns(new OrderToReturnDto());

        var sut = CreateService(uow, basketRepo, mapper);

        var result = await sut.CreateOrderAsync(Request, "buyer@example.com", "basket-1", cts.Token);

        Assert.True(result.IsSuccess);
        Assert.Equal(3, product.QuantityInStock);
        Assert.NotNull(savedOrder);
        Assert.Equal(OrderStatus.AwaitingPayment, savedOrder!.Status);
        productRepo.Verify(r => r.Update(product), Times.Once);
        uow.Verify(u => u.SaveChangesAsync(cts.Token), Times.Once);
    }

    [Fact]
    public async Task CreateOrderAsync_ForeignBasketId_ReturnsForbidden()
    {
        var basketRepo = new Mock<IBasketRepository>();
        var sut = CreateService(new Mock<IUnitOfWork>(), basketRepo, new Mock<IMapper>());

        var result = await sut.CreateOrderAsync(Request, "buyer@example.com", "another-users-id");

        Assert.False(result.IsSuccess);
        Assert.Equal("Basket.Forbidden", result.Errors[0].Code);
        basketRepo.Verify(
            r => r.GetBasketAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task CreateOrderAsync_ConcurrentReservation_ReturnsConflict()
    {
        var product = new Product { Id = 1, Name = "Shirt", PictureUrl = "shirt.jpg", Price = 10m, QuantityInStock = 1 };
        var basket = new CustomerBasket
        {
            Id = "basket-1",
            Items = [new BasketItem { Id = 1, ProductName = "Shirt", PictureUrl = "shirt.jpg", Price = 10m, Quantity = 1 }]
        };

        var basketRepo = new Mock<IBasketRepository>();
        basketRepo.Setup(r => r.GetBasketAsync("basket-1", It.IsAny<CancellationToken>())).ReturnsAsync(basket);

        var productRepo = new Mock<IGenericRepository<Product, int>>();
        productRepo.Setup(r => r.GetAllAsync(It.IsAny<ISpecifications<Product, int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { product });

        var deliveryRepo = new Mock<IGenericRepository<DeliveryMethod, int>>();
        deliveryRepo.Setup(r => r.GetByIdAsync(1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DeliveryMethod { Id = 1, Cost = 5m, Description = "Standard" });

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.GetRepository<Product, int>()).Returns(productRepo.Object);
        uow.Setup(u => u.GetRepository<DeliveryMethod, int>()).Returns(deliveryRepo.Object);
        uow.Setup(u => u.GetRepository<Order, Guid>()).Returns(new Mock<IGenericRepository<Order, Guid>>().Object);
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DbUpdateConcurrencyException());

        var mapper = new Mock<IMapper>();
        mapper.Setup(m => m.Map<OrderAddress>(It.IsAny<AddressDto>()))
            .Returns(new OrderAddress { City = "Cairo", Street = "Main", Country = "Egypt", FirstName = "A", LastName = "B" });

        var sut = CreateService(uow, basketRepo, mapper);

        var result = await sut.CreateOrderAsync(Request, "buyer@example.com", "basket-1");

        Assert.False(result.IsSuccess);
        Assert.Equal("Stock.ConcurrencyConflict", result.Errors[0].Code);
    }
}
