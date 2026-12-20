using OrderServiceGrpc.Models.Dtos;

namespace OrderServiceGrpc.Helpers.Converters
{
    public static class OrderCartMapper
    {
        // Cart -> Order (checkout). Produces a new, unsaved order (Id = 0).
        public static OrderDto ToOrder(
            CartDto cart,
            string orderStatus = "PENDING",
            int orderCounter = 0,
            DateTime? now = null)
        {
            var utcNow = now ?? DateTime.UtcNow;
            var ts = ToTimestamp(utcNow);

            var items = cart.Items
                .Select(i => new { Item = i, Qty = i.Quantity - i.UnavailableQuantity })
                .Where(x => x.Qty > 0) // skip lines with nothing available
                .Select(x => new OrderItemDto
                {
                    Id = 0,
                    OrderId = 0,
                    ProductId = x.Item.ProductId,
                    Quantity = x.Qty,
                    UnitPrice = (double)x.Item.UnitPrice,
                    GrossAmount = (double)(x.Item.UnitPrice * x.Qty),
                    Status = orderStatus,
                    CreatedBy = cart.UserId,
                    CreatedDate = ts,
                    ModifiedBy = cart.UserId,
                    ModifiedDate = ts,
                    IsDeleted = false
                })
                .ToList();

            return new OrderDto
            {
                Id = 0,
                OrderDate = ts,
                OrderCounter = orderCounter,
                UserId = cart.UserId,
                Status = orderStatus,
                NetAmount = items.Sum(i => i.GrossAmount),
                CreatedBy = cart.UserId,
                CreatedDate = ts,
                ModifiedBy = cart.UserId,
                ModifiedDate = ts,
                IsDeleted = false,
                Items = items
            };
        }

        // Order -> Cart (e.g. restoring a cart after cancel). Produces a new, unsaved cart.
        public static CartDto ToCart(
            OrderDto order,
            int cartStatusId,
            string cartStatusName,
            int cartItemStatusId,
            TimeSpan? reservationWindow = null,
            DateTime? now = null)
        {
            var utcNow = now ?? DateTime.UtcNow;
            var expires = utcNow + (reservationWindow ?? TimeSpan.FromMinutes(15));

            return new CartDto
            {
                Id = 0,
                UserId = order.UserId,
                StatusId = cartStatusId,
                StatusName = cartStatusName,
                CreatedAt = utcNow,
                CreatedBy = order.UserId,
                Items = (order.Items ?? new List<OrderItemDto>())
                    .Where(i => !i.IsDeleted)
                    .Select(i => new CartItemDto
                    {
                        Id = 0,
                        CartId = 0,
                        ProductId = i.ProductId,
                        Quantity = i.Quantity,
                        UnitPrice = Math.Round((decimal)i.UnitPrice, 2),
                        ReservationExpiresAt = expires,
                        StatusId = cartItemStatusId,
                        CreatedAt = utcNow,
                        CreatedBy = order.UserId
                    })
                    .ToList()
            };
        }

        // Adapt these two to your TimestampDto
        private static TimestampDto ToTimestamp(DateTime dateTime)
        {
            // Treat unspecified kinds as UTC, convert local to UTC
            var utc = dateTime.Kind switch
            {
                DateTimeKind.Utc => dateTime,
                DateTimeKind.Local => dateTime.ToUniversalTime(),
                _ => DateTime.SpecifyKind(dateTime, DateTimeKind.Utc)
            };

            var sinceEpoch = utc - DateTime.UnixEpoch;
            var seconds = (long)Math.Floor(sinceEpoch.TotalSeconds);
            var nanos = (int)((sinceEpoch.Ticks - seconds * TimeSpan.TicksPerSecond) * 100);

            return new TimestampDto { Seconds = seconds, Nanos = nanos };
        }

        public static DateTime ToDateTime(TimestampDto ts) =>
            DateTime.UnixEpoch
            .AddSeconds(ts.Seconds)
            .AddTicks(ts.Nanos / 100);   // 1 tick = 100 ns
    }
}
