using E_Commerce.Domain.Entities.Orders;
using E_Commerce.Infrastructure.Data;
using E_Commerce.Infrastructure.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace E_Commerce.Infrastructure.Services;

/// <summary>
/// Releases stock that was reserved for an order the customer never paid for.
/// Order.RowVersion makes this safe to run concurrently with payment webhooks.
/// </summary>
internal sealed class ReservationExpiryService(
    IServiceScopeFactory scopeFactory,
    IOptions<ReservationOptions> options,
    ILogger<ReservationExpiryService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMinutes(Math.Max(1, options.Value.ScanIntervalMinutes));

        using var timer = new PeriodicTimer(interval);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await ReleaseExpiredReservationsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // A failed sweep must not kill the host; the next tick will try again.
                logger.LogError(ex, "Failed to release expired stock reservations.");
            }
        }
    }

    private async Task ReleaseExpiredReservationsAsync(CancellationToken ct)
    {
        var cutoff = DateTime.UtcNow.AddMinutes(-options.Value.ExpiryMinutes);

        using var scope = scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<StoreDbContext>();

        var expiredOrderIds = await dbContext.Orders
            .AsNoTracking()
            .Where(o => o.Status == OrderStatus.AwaitingPayment && o.OrderDate < cutoff)
            .OrderBy(o => o.OrderDate)
            .Take(Math.Max(1, options.Value.BatchSize))
            .Select(o => o.Id)
            .ToListAsync(ct);

        var released = 0;

        foreach (var orderId in expiredOrderIds)
        {
            // One isolated save per order: a webhook touching one order must not delay
            // the release of unrelated reservations in the same batch.
            if (await TryReleaseAsync(orderId, cutoff, ct))
                released++;
        }

        if (released > 0)
            logger.LogInformation("Released {Count} expired stock reservations.", released);
    }

    private async Task<bool> TryReleaseAsync(Guid orderId, DateTime cutoff, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<StoreDbContext>();

        var released = await ReservationExpiry.ReleaseAsync(dbContext, orderId, cutoff, ct);

        if (!released)
            logger.LogDebug("Reservation expiry skipped order {OrderId} (settled or lost a concurrency race).", orderId);

        return released;
    }
}
