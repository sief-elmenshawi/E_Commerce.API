using AutoMapper;
using E_Commerce.Application.Contracts;
using E_Commerce.Application.DTOs.Payments;
using E_Commerce.Application.Services;
using E_Commerce.Domain.Common;
using E_Commerce.Domain.Contracts;
using E_Commerce.Domain.Entities.Orders;
using E_Commerce.Domain.Entities.Payments;
using E_Commerce.Domain.Entities.Products;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;
using E_Commerce.Application.Common;

namespace E_Commerce.Tests.Services;

public class PaymentServiceTests
{
    private const string Json = "{}";
    private const string Signature = "sig";
    private const string PaymentIntentId = "pi_test";

    private static (Payment payment, Order order, Product product) CreateFixture(
        PaymentStatus paymentStatus = PaymentStatus.Pending,
        OrderStatus orderStatus = OrderStatus.Pending)
    {
        var product = new Product
        {
            Id = 1,
            Name = "Shirt",
            PictureUrl = "shirt.jpg",
            Price = 10m,
            QuantityInStock = 5
        };

        var order = new Order
        {
            Id = Guid.NewGuid(),
            BuyerEmail = "buyer@example.com",
            SubTotal = 20m,
            Status = orderStatus,
            DeliveryMethod = new DeliveryMethod { Id = 1, Cost = 5m, Description = "Standard" },
            DeliveryMethodId = 1,
            Item =
            [
                new OrderItem
                {
                    Id = 1,
                    Price = 10m,
                    Quantity = 2,
                    Product = new ProductItemOrdered { ProductId = product.Id, ProductName = product.Name, PictureUrl = product.PictureUrl }
                }
            ]
        };

        var payment = new Payment
        {
            Id = Guid.NewGuid(),
            OrderId = order.Id,
            Order = order,
            Status = paymentStatus,
            PaymentIntentId = PaymentIntentId
        };

        return (payment, order, product);
    }

    private static Mock<IGenericRepository<TEntity, TKey>> MockRepo<TEntity, TKey>() where TEntity : BaseEntity<TKey>
        => new();

    private static Mock<IPaymentGateway> MockGateway(string eventId, PaymentWebhookEventType eventType)
    {
        var gateway = new Mock<IPaymentGateway>();
        gateway.Setup(g => g.ParseWebhookEvent(Json, Signature)).Returns(new PaymentWebhookEvent
        {
            StripeEventId = eventId,
            PaymentIntentId = PaymentIntentId,
            EventType = eventType
        });
        return gateway;
    }

    private static Mock<IUnitOfWork> MockUow(
        Payment payment,
        Mock<IGenericRepository<Payment, Guid>> paymentRepo,
        Mock<IGenericRepository<Order, Guid>> orderRepo,
        Mock<IGenericRepository<ProcessedWebhookEvent, Guid>> processedRepo,
        Mock<IGenericRepository<Product, int>>? productRepo = null)
    {
        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.GetRepository<Payment, Guid>()).Returns(paymentRepo.Object);
        uow.Setup(u => u.GetRepository<Order, Guid>()).Returns(orderRepo.Object);
        uow.Setup(u => u.GetRepository<ProcessedWebhookEvent, Guid>()).Returns(processedRepo.Object);
        if (productRepo is not null)
            uow.Setup(u => u.GetRepository<Product, int>()).Returns(productRepo.Object);
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        return uow;
    }

    private static PaymentService CreateService(Mock<IUnitOfWork> uow, Mock<IPaymentGateway> gateway)
        => new(uow.Object, new Mock<IMapper>().Object, gateway.Object);

    [Fact]
    public async Task HandleStripeWebhookAsync_ReservedOrderSucceeded_ConfirmsPaymentWithoutTouchingStock()
    {
        var (payment, order, product) = CreateFixture(orderStatus: OrderStatus.AwaitingPayment);

        var paymentRepo = MockRepo<Payment, Guid>();
        paymentRepo.Setup(r => r.GetByIdAsync(It.IsAny<ISpecifications<Payment, Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(payment);
        var processedRepo = MockRepo<ProcessedWebhookEvent, Guid>();
        processedRepo.Setup(r => r.CountAsync(It.IsAny<ISpecifications<ProcessedWebhookEvent, Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);
        var productRepo = MockRepo<Product, int>();
        var uow = MockUow(payment, paymentRepo, MockRepo<Order, Guid>(), processedRepo, productRepo);

        var sut = CreateService(uow, MockGateway("evt_success", PaymentWebhookEventType.Succeeded));

        var result = await sut.HandleStripeWebhookAsync(Json, Signature);

        Assert.True(result.IsSuccess);
        Assert.Equal(PaymentStatus.Succeeded, payment.Status);
        Assert.Equal(OrderStatus.PaymentReceived, order.Status);
        Assert.Equal(5, product.QuantityInStock);
        uow.Verify(u => u.GetRepository<Product, int>(), Times.Never);
        processedRepo.Verify(r => r.Add(It.Is<ProcessedWebhookEvent>(e => e.StripeEventId == "evt_success")), Times.Once);
    }

    [Fact]
    public async Task HandleStripeWebhookAsync_UnreservedOrderSucceeded_MarksRequiresReviewWithoutFailingWebhook()
    {
        var (payment, order, product) = CreateFixture(orderStatus: OrderStatus.Pending);

        var paymentRepo = MockRepo<Payment, Guid>();
        paymentRepo.Setup(r => r.GetByIdAsync(It.IsAny<ISpecifications<Payment, Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(payment);
        var processedRepo = MockRepo<ProcessedWebhookEvent, Guid>();
        processedRepo.Setup(r => r.CountAsync(It.IsAny<ISpecifications<ProcessedWebhookEvent, Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);
        var uow = MockUow(payment, paymentRepo, MockRepo<Order, Guid>(), processedRepo);

        var sut = CreateService(uow, MockGateway("evt_legacy", PaymentWebhookEventType.Succeeded));

        var result = await sut.HandleStripeWebhookAsync(Json, Signature);

        // Stripe gets a 2xx - no endless retries for money already captured.
        Assert.True(result.IsSuccess);
        Assert.Equal(PaymentStatus.RequiresReview, payment.Status);
        Assert.Equal(OrderStatus.RequiresReview, order.Status);
        Assert.Equal(5, product.QuantityInStock);
    }

    [Fact]
    public async Task HandleStripeWebhookAsync_FailedEventOnReservedOrder_ReleasesStock()
    {
        var (payment, order, product) = CreateFixture(orderStatus: OrderStatus.AwaitingPayment);

        var paymentRepo = MockRepo<Payment, Guid>();
        paymentRepo.Setup(r => r.GetByIdAsync(It.IsAny<ISpecifications<Payment, Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(payment);
        var processedRepo = MockRepo<ProcessedWebhookEvent, Guid>();
        processedRepo.Setup(r => r.CountAsync(It.IsAny<ISpecifications<ProcessedWebhookEvent, Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);
        var productRepo = MockRepo<Product, int>();
        productRepo.Setup(r => r.GetAllAsync(It.IsAny<ISpecifications<Product, int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { product });
        var uow = MockUow(payment, paymentRepo, MockRepo<Order, Guid>(), processedRepo, productRepo);

        var sut = CreateService(uow, MockGateway("evt_failed", PaymentWebhookEventType.Failed));

        var result = await sut.HandleStripeWebhookAsync(Json, Signature);

        Assert.True(result.IsSuccess);
        Assert.Equal(PaymentStatus.Failed, payment.Status);
        Assert.Equal(OrderStatus.PaymentFailed, order.Status);
        Assert.Equal(7, product.QuantityInStock);
    }

    [Fact]
    public async Task HandleStripeWebhookAsync_FailedEventOnExpiredOrder_PreservesExpiredStatus()
    {
        var (payment, order, product) = CreateFixture(orderStatus: OrderStatus.Expired);

        var paymentRepo = MockRepo<Payment, Guid>();
        paymentRepo.Setup(r => r.GetByIdAsync(It.IsAny<ISpecifications<Payment, Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(payment);
        var processedRepo = MockRepo<ProcessedWebhookEvent, Guid>();
        processedRepo.Setup(r => r.CountAsync(It.IsAny<ISpecifications<ProcessedWebhookEvent, Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);
        var uow = MockUow(payment, paymentRepo, MockRepo<Order, Guid>(), processedRepo);

        var sut = CreateService(uow, MockGateway("evt_late_failed", PaymentWebhookEventType.Failed));

        var result = await sut.HandleStripeWebhookAsync(Json, Signature);

        Assert.True(result.IsSuccess);
        Assert.Equal(OrderStatus.Expired, order.Status);
        Assert.Equal(5, product.QuantityInStock);
        uow.Verify(u => u.GetRepository<Product, int>(), Times.Never);
    }

    [Fact]
    public async Task HandleStripeWebhookAsync_LateFailureEvent_DoesNotRegressSucceededPayment()
    {
        var (payment, order, product) = CreateFixture(
            PaymentStatus.Succeeded, OrderStatus.PaymentReceived);

        var paymentRepo = MockRepo<Payment, Guid>();
        paymentRepo.Setup(r => r.GetByIdAsync(It.IsAny<ISpecifications<Payment, Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(payment);
        var processedRepo = MockRepo<ProcessedWebhookEvent, Guid>();
        processedRepo.Setup(r => r.CountAsync(It.IsAny<ISpecifications<ProcessedWebhookEvent, Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);
        var uow = MockUow(payment, paymentRepo, MockRepo<Order, Guid>(), processedRepo);

        var sut = CreateService(uow, MockGateway("evt_late_failure", PaymentWebhookEventType.Failed));

        var result = await sut.HandleStripeWebhookAsync(Json, Signature);

        Assert.True(result.IsSuccess);
        Assert.Equal(PaymentStatus.Succeeded, payment.Status);
        Assert.Equal(OrderStatus.PaymentReceived, order.Status);
        Assert.Equal(5, product.QuantityInStock);
        uow.Verify(u => u.GetRepository<Product, int>(), Times.Never);
        paymentRepo.Verify(r => r.Update(It.IsAny<Payment>()), Times.Never);
        processedRepo.Verify(r => r.Add(It.Is<ProcessedWebhookEvent>(e => e.StripeEventId == "evt_late_failure")), Times.Once);
    }

    [Fact]
    public async Task HandleStripeWebhookAsync_DuplicateDeliveryWinningRace_IsIdempotent()
    {
        var (payment, _, _) = CreateFixture(orderStatus: OrderStatus.AwaitingPayment);

        var paymentRepo = MockRepo<Payment, Guid>();
        paymentRepo.Setup(r => r.GetByIdAsync(It.IsAny<ISpecifications<Payment, Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(payment);
        var processedRepo = MockRepo<ProcessedWebhookEvent, Guid>();
        processedRepo.SetupSequence(r => r.CountAsync(It.IsAny<ISpecifications<ProcessedWebhookEvent, Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(0)
            .ReturnsAsync(1);
        var uow = MockUow(payment, paymentRepo, MockRepo<Order, Guid>(), processedRepo);
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DbUpdateException("Unique constraint violation"));

        var sut = CreateService(uow, MockGateway("evt_duplicate", PaymentWebhookEventType.Succeeded));

        var result = await sut.HandleStripeWebhookAsync(Json, Signature);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task CreatePaymentAsync_CancelledUpdate_PropagatesCancellation()
    {
        var (payment, order, _) = CreateFixture(orderStatus: OrderStatus.AwaitingPayment);
        order.Payments.Add(payment);

        var orderRepo = MockRepo<Order, Guid>();
        orderRepo.Setup(r => r.GetByIdAsync(It.IsAny<ISpecifications<Order, Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);

        var gateway = new Mock<IPaymentGateway>();
        gateway.Setup(g => g.UpdatePaymentIntentAsync(It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OperationCanceledException());

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.GetRepository<Order, Guid>()).Returns(orderRepo.Object);
        uow.Setup(u => u.GetRepository<Payment, Guid>()).Returns(MockRepo<Payment, Guid>().Object);

        var sut = CreateService(uow, gateway);

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.CreatePaymentAsync("buyer@example.com", new CreatePaymentRequest { OrderId = order.Id }));

        gateway.Verify(g => g.CreatePaymentIntentAsync(It.IsAny<decimal>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreatePaymentAsync_InvalidStoredIntent_UsesNewIdempotencyKey()
    {
        var (payment, order, _) = CreateFixture(orderStatus: OrderStatus.AwaitingPayment);
        order.Payments.Add(payment);

        var orderRepo = MockRepo<Order, Guid>();
        orderRepo.Setup(r => r.GetByIdAsync(It.IsAny<ISpecifications<Order, Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);

        var gateway = new Mock<IPaymentGateway>();
        gateway.Setup(g => g.UpdatePaymentIntentAsync(It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("intent expired"));
        gateway.Setup(g => g.CreatePaymentIntentAsync(It.IsAny<decimal>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CreatePaymentResponse { PaymentIntentId = "pi_new", ClientSecret = "secret" });

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.GetRepository<Order, Guid>()).Returns(orderRepo.Object);
        uow.Setup(u => u.GetRepository<Payment, Guid>()).Returns(MockRepo<Payment, Guid>().Object);
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var sut = CreateService(uow, gateway);

        var result = await sut.CreatePaymentAsync("buyer@example.com", new CreatePaymentRequest { OrderId = order.Id });

        Assert.True(result.IsSuccess);
        Assert.Equal("pi_new", payment.PaymentIntentId);
        gateway.Verify(g => g.CreatePaymentIntentAsync(
            It.IsAny<decimal>(),
            It.Is<string>(key => key != $"create-payment-{order.Id}" && key.Contains(PaymentIntentId)),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreatePaymentAsync_ExpiredOrder_DoesNotCreatePaymentIntent()
    {
        var (payment, order, _) = CreateFixture(orderStatus: OrderStatus.Expired);
        order.Payments.Add(payment);

        var orderRepo = MockRepo<Order, Guid>();
        orderRepo.Setup(r => r.GetByIdAsync(It.IsAny<ISpecifications<Order, Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);
        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.GetRepository<Order, Guid>()).Returns(orderRepo.Object);
        var gateway = new Mock<IPaymentGateway>();
        var sut = CreateService(uow, gateway);

        var result = await sut.CreatePaymentAsync("buyer@example.com", new CreatePaymentRequest { OrderId = order.Id });

        Assert.False(result.IsSuccess);
        Assert.Equal("Order.NotPayable", result.Errors[0].Code);
        gateway.Verify(g => g.CreatePaymentIntentAsync(It.IsAny<decimal>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreatePaymentAsync_UniqueIntentViolation_ReturnsConflict()
    {
        var (_, order, _) = CreateFixture(orderStatus: OrderStatus.AwaitingPayment);

        var orderRepo = MockRepo<Order, Guid>();
        orderRepo.Setup(r => r.GetByIdAsync(It.IsAny<ISpecifications<Order, Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(order);
        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.GetRepository<Order, Guid>()).Returns(orderRepo.Object);
        uow.Setup(u => u.GetRepository<Payment, Guid>()).Returns(MockRepo<Payment, Guid>().Object);
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DbUpdateException(
                "Cannot insert duplicate key row",
                new Exception("IX_Payments_PaymentIntentId")));

        var gateway = new Mock<IPaymentGateway>();
        gateway.Setup(g => g.CreatePaymentIntentAsync(It.IsAny<decimal>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CreatePaymentResponse { PaymentIntentId = "pi_test", ClientSecret = "secret" });

        var sut = CreateService(uow, gateway);

        var result = await sut.CreatePaymentAsync("buyer@example.com", new CreatePaymentRequest { OrderId = order.Id });

        Assert.False(result.IsSuccess);
        Assert.Equal("Payment.ConcurrentCreate", result.Errors[0].Code);
    }
}
