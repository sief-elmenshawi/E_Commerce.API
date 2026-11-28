using E_Commerce.Domain.Entities.Payments;

namespace E_Commerce.Application.Specifications;

internal class PaymentByIntentIdSpecification : BaseSpecification<Payment, Guid>
{
    public PaymentByIntentIdSpecification(string paymentIntentId)
        : base(x => x.PaymentIntentId == paymentIntentId)
    {
        AddInclude(x => x.Order);
        // Stock is decremented from the order items when a succeeded webhook arrives.
        // Without this include the collection is empty and no stock is ever updated.
        AddInclude(x => x.Order.Item);
    }
}
