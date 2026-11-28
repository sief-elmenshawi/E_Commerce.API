using E_Commerce.Application.Specifications;
using E_Commerce.Domain.Entities.Orders;
using E_Commerce.Domain.Entities.Payments;
using Xunit;

namespace E_Commerce.Tests.Specifications;

public class PaymentByIntentIdSpecificationTests
{
    [Fact]
    public void Specification_IncludesOrderItems_UsedForStockDecrement()
    {
        var spec = new PaymentByIntentIdSpecification("pi_test");

        var order = new Order
        {
            Id = Guid.NewGuid(),
            Item = [new OrderItem { Id = 1, Product = new ProductItemOrdered { ProductId = 1 } }]
        };
        var payment = new Payment { Id = Guid.NewGuid(), OrderId = order.Id, Order = order };

        Assert.Contains(spec.IncludeExpressions, include =>
            ReferenceEquals(include.Compile()(payment), order.Item));
    }
}
