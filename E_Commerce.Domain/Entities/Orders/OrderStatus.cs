using System;
using System.Collections.Generic;
using System.Text;

namespace E_Commerce.Domain.Entities.Orders
{
    public enum OrderStatus
    {
        Pending = 0,
        PaymentReceived = 1,
        PaymentFailed = 2,
        // Stock has been reserved for this order while we wait for payment.
        AwaitingPayment = 3,
        // Reservation timed out before payment completed; stock was released.
        Expired = 4,
        // Money was captured but stock could not be guaranteed - needs manual review.
        RequiresReview = 5
    }
}
