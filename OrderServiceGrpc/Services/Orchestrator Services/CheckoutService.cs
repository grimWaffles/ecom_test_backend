using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using OrderServiceGrpc.Database;
using OrderServiceGrpc.Helpers;
using OrderServiceGrpc.Helpers.Converters;
using OrderServiceGrpc.Models;
using OrderServiceGrpc.Models.Dtos;
using OrderServiceGrpc.Models.Entities;
using OrderServiceGrpc.Protos;
using StackExchange.Redis;
using System.Data;

namespace OrderServiceGrpc.Services
{
    public interface ICheckoutService
    {
        Task<(bool, CartDto?)> CheckoutCartAsync(int cartId, int userId);
    }

    public class CheckoutService : ICheckoutService
    {
        private readonly IDBContext _context;
        private readonly IDbTransactionManager _trxMngr;
        private readonly ILogger<CheckoutService> _logger;
        private readonly ICartService _cartService;
        private readonly IInventoryService _inventoryService;
        private readonly IOrderService _orderService;
        private readonly IOrderOutboxService _orderOutboxService;
        private readonly IConfiguration _config;
        private readonly int _reservationMinutes = 10;

        public CheckoutService(ILogger<CheckoutService> logger, IDBContext dbContext, IDbTransactionManager trxMngr, IConfiguration config, ICartService cartService, IInventoryService inventoryService, IOrderService orderService, IOrderOutboxService orderOutboxService)
        {
            _logger = logger; _context = dbContext; _trxMngr = trxMngr; _config = config; _cartService = cartService; _inventoryService = inventoryService; _orderService = orderService; _orderOutboxService = orderOutboxService;
            _reservationMinutes = config.GetSection("InventoryLockInMinutes") != null ? Convert.ToInt32(config.GetSection("InventoryLockInMinutes").Value) : _reservationMinutes;
        }

        public async Task<(bool, CartDto?)> CheckoutCartAsync(int cartId, int userId)
        {
            try
            {
                await _trxMngr.BeginTransactionAsync();

                (bool status, CartDto? result) = await ProcessUserCart(cartId, userId);

                if (!status)
                {
                    await _trxMngr.RollbackTransactionAsync();
                    return (status, result);
                }

                OrderDto orderDtoToInsert = OrderCartMapper.ToOrder(result);

                ConsumerResponseModel responseModel = await _orderService.CreateOrder(orderDtoToInsert, userId);

                int insertedOrderId = responseModel.InsertedOrderId;

                OrderModel resModel = await _orderService.GetOrderEntityById(insertedOrderId);

                OrderOutbox outboxEntry = new OrderOutbox()
                {
                    AggregateId = insertedOrderId,
                    AggregateType = "Order",
                    EventType = "OrderCreated",
                    Topic = "order-create-success",
                    PartitionKey = insertedOrderId.ToString(),
                    Payload = System.Text.Json.JsonSerializer.Serialize(resModel),
                    Headers = "{}",
                    StatusId = 1, // Assuming 1 is the status for 'Pending'
                    RetryCount = 0,
                    CreatedAt = DateTime.UtcNow,
                    ScheduledAt = DateTime.UtcNow
                };

                await _orderOutboxService.CreateAsync(outboxEntry);

                await _context.SaveChangesAsync();
                await _trxMngr.CommitTransactionAsync();

                return (status, result);
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Failed to checkout cart");
                await _trxMngr.RollbackTransactionAsync();

                return (false, null);
            }
        }

        private async Task<(bool, CartDto?)> ProcessUserCart(int cartId, int userId)
        {
            try
            {
                //Mark the cart as checked-out to avoid double taps
                if (!await _cartService.UpdateCartStatusBeforeCheckout(cartId, userId))
                {
                    _logger.LogWarning("Checkout failed: cart not found, not active, or already processing. CartId: {cartId}, UserId: {userId}", cartId, userId);
                    return (false, null);
                }

                // 2. Load after the claim, so the contents are what you actually reserve
                _context.ClearTrackers();

                var cart = await _cartService.GetCartByCartIdAndUserId(cartId, userId, true, CartStatusIds.CheckedOut);

                if (cart == null || cart.Items.Count == 0)
                    return (false, null); // uncommitted, so the claim rolls back


                //Get Inventory dictionary for the items in cart
                List<int> productIdsFromCartItems = cart.Items.Select(x => x.ProductId).ToList();

                List<Inventory> inventoryList = await _inventoryService.GetInventoryDictionaryByProductIds(productIdsFromCartItems);
                Dictionary<int, int> inventoryDic = inventoryList.ToDictionary(x => x.ProductId, x => x.Quantity - x.ReservedQuantity);

                _cartService.MarkCartItemAvailability(cart.Items, inventoryDic, userId, _reservationMinutes);

                //if any Items are unavailable return false
                if (cart.Items.Any(i => i.StatusId == CartItemStatusIds.Unavailable))
                {
                    cart.StatusId = CartStatusIds.Active;

                    var failedDto = CartMappingExtensions.ToDto(cart);

                    // Discard all pending in-memory changes (nothing was saved)
                    _context.ClearTrackers();

                    return (false, failedDto);
                }

                //else Reserve the Items in the database
                Dictionary<int, int> cartItemDic = cart.Items.ToDictionary(i => i.ProductId, i => i.Quantity);

                bool inventoryUpdated = await _inventoryService.ReserveInventoryAsync(cartItemDic, userId);

                if (!inventoryUpdated)
                {
                    cart.StatusId = CartStatusIds.Active;
                    var failedDto = CartMappingExtensions.ToDto(cart);
                    _context.ClearTrackers();
                    return (false, failedDto); // uncommitted transaction rolls back on dispose
                }

                //Soft Delete cart Items and send the dto
                (bool status, string message, Models.Entities.Cart? deletedCart) = await _cartService.DeleteCartAsync(cart.Id, userId);
                
                if (!status)
                {
                    return (false, null);
                }

                CartDto dtoToReturn = CartMappingExtensions.ToDto(cart);

                return (true, dtoToReturn);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Checkout failed for CartId: {cartId} and UserId: {userId}", cartId, userId);

                _context.ClearTrackers();

                throw;
            }
        }



        // TODO Call create order

        //TODO Call OrderOutbox


        //await _uow.Outbox.CreateAsync(outboxEntry);

        //For Update Order
        //OrderOutbox outboxEntry = new OrderOutbox()
        //{
        //    AggregateId = dto.Id,
        //    AggregateType = "Order",
        //    EventType = "OrderUpdated",
        //    Topic = "order-update-success",
        //    PartitionKey = dto.Id.ToString(),
        //    Payload = System.Text.Json.JsonSerializer.Serialize(OrderMapper.EntityToMessage(dbModel)),
        //    Headers = "{}",
        //    StatusId = 1, // Assuming 1 is the status for 'Pending'
        //    RetryCount = 0,
        //    CreatedAt = DateTime.UtcNow,
        //    ScheduledAt = DateTime.UtcNow
        //};

        //await _uow.Outbox.CreateAsync(outboxEntry);

        //For Delete

        //Insert #2 - Outbox entry
        //OrderOutbox outboxEntry = new OrderOutbox()
        //{
        //    AggregateId = orderId,
        //    AggregateType = "Order",
        //    EventType = "OrderDeleted",
        //    Topic = "order-delete-success",
        //    PartitionKey = orderId.ToString(),
        //    Payload = System.Text.Json.JsonSerializer.Serialize(new { orderId = orderId, userId = userId }),
        //    Headers = "{}",
        //    StatusId = 1, // Assuming 1 is the status for 'Pending'
        //    RetryCount = 0,
        //    CreatedAt = DateTime.UtcNow,
        //    ScheduledAt = DateTime.UtcNow
        //};

        //await _uow.Outbox.CreateAsync(outboxEntry);

    }
}
