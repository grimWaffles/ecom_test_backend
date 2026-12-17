using Confluent.Kafka;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using OrderServiceGrpc.Database;
using OrderServiceGrpc.Helpers;
using OrderServiceGrpc.Models.Dtos;
using OrderServiceGrpc.Models.Entities;
using System.Data;

namespace OrderServiceGrpc.Services.BackgroundServices
{
    public class InventoryReservationCleanerService : BackgroundService
    {
        private readonly ILogger<InventoryReservationCleanerService> _logger;
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly int _systemUserId = 1;
        private const int DelayInSeconds = 6000;

        public InventoryReservationCleanerService(ILogger<InventoryReservationCleanerService> logger, IServiceScopeFactory scopeFactory)
        {
            _logger = logger;
            _scopeFactory = scopeFactory;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(DelayInSeconds, stoppingToken);
                    await CleanInventoryReservations(stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    _logger.LogInformation("OutboxExecutor is stopping due to cancellation request.");
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "An error occurred in OutboxExecutor.");
                    throw;
                }
            }
        }

        private async Task CleanInventoryReservations(CancellationToken cancellationToken)
        {
            using IServiceScope scope = _scopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var cartService = scope.ServiceProvider.GetRequiredService<ICartService>();
            var inventoryService = scope.ServiceProvider.GetRequiredService<IInventoryService>();

            await using IDbContextTransaction transaction = await context.Database.BeginTransactionAsync(cancellationToken);

            try
            {
                DateTime now = DateTime.UtcNow;

                List<CartItem> expiredItems = await cartService.GetExpiredReservedItems(now, cancellationToken);
                if (expiredItems.Count == 0)
                    return;

                cartService.MarkItemsReservationExpired(expiredItems, now, _systemUserId);

                await cartService.ReactivateCheckedOutCarts(
                    expiredItems.Select(x => x.CartId), now, _systemUserId, cancellationToken);

                Dictionary<int, int> toRelease = cartService.SumQuantitiesByProduct(expiredItems);
                await inventoryService.ReleaseReservedQuantities(toRelease, now, _systemUserId, cancellationToken);

                await context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("Reservation cleanup cancelled");
            }
            catch (DbUpdateConcurrencyException e)
            {
                _logger.LogWarning(e, "Concurrent update during reservation cleanup; will retry next cycle");
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Reservation cleanup failed");
            }
        }
    }
}
