using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using OrderServiceGrpc.Database;
using OrderServiceGrpc.Helpers;
using OrderServiceGrpc.Helpers.Converters;
using OrderServiceGrpc.Models.Dtos;
using OrderServiceGrpc.Models.Entities;
using OrderServiceGrpc.Protos;
using System.Data;

namespace OrderServiceGrpc.Services
{
    public interface ICheckoutService
    {
        Task<(bool, CartDto?)> CheckoutCartAsync(int cartId, int userId);
    }

    public class CheckoutService : ICheckoutService
    {
        private readonly AppDbContext _context;
        private readonly ILogger<CheckoutService> _logger;
        private readonly ICartService _cartService;
        private readonly IInventoryService _inventoryService;
        private readonly IConfiguration _config;
        private readonly int _reservationMinutes = 10;

        public CheckoutService(ILogger<CheckoutService> logger, AppDbContext dbContext, IConfiguration config, ICartService cartService, IInventoryService inventoryService)
        {
            _logger = logger; _context = dbContext; _config = config; _cartService = cartService; _inventoryService = inventoryService;
            _reservationMinutes = config.GetSection("InventoryLockInMinutes") != null ? Convert.ToInt32(config.GetSection("InventoryLockInMinutes").Value) : _reservationMinutes;
        }
         
        public async Task<(bool, CartDto?)> CheckoutCartAsync(int cartId, int userId)
        {
            (bool status, CartDto? result) = await ProcessUserCart(cartId, userId);

            if (!status)
            {
                return (status, result);
            }

            // TODO Call create order

            return (status, result);
        }

        private async Task<(bool, CartDto?)> ProcessUserCart(int cartId, int userId)
        {
            await using IDbContextTransaction transaction = await _context.Database.BeginTransactionAsync();
            
            try
            {
                //Mark the cart as checked-out to avoid double taps
                if (!await _cartService.UpdateCartStatusBeforeCheckout(cartId, userId))
                {
                    _logger.LogWarning("Checkout failed: cart not found, not active, or already processing. CartId: {cartId}, UserId: {userId}", cartId, userId);
                    return (false, null);
                }

                // 2. Load after the claim, so the contents are what you actually reserve
                var cart = await _cartService.GetCartByCartIdAndUserId(cartId, userId, true, CartStatusIds.CheckedOut);

                if (cart == null || cart.Items.Count == 0)
                    return (false, null); // uncommitted, so the claim rolls back

                cart.StatusId = CartStatusIds.CheckedOut;

                //Get Inventory dictionary for the items in cart
                List<int> productIdsFromCartItems = cart.Items.Select(x => x.ProductId).ToList();
                
                List<Inventory> inventoryList = await _inventoryService.GetInventoryDictionaryByProductIds(productIdsFromCartItems);
                Dictionary<int, int> inventoryDic = inventoryList.ToDictionary(x => x.ProductId, x => x.Quantity - x.ReservedQuantity); 
                
                cart.Items = _cartService.MarkCartItemAvailability(cart.Items, inventoryDic, userId);

                //if any Items are unavailable return false
                if(cart.Items.Any(i=> i.StatusId == CartItemStatusIds.Unavailable))
                {
                    cart.StatusId = CartStatusIds.Active;
                    
                    var failedDto = CartMappingExtensions.ToDto(cart);

                    // Discard all pending in-memory changes (nothing was saved)
                    _context.ChangeTracker.Clear();

                    return (false, failedDto);
                }

                //else Reserve the Items in the database
                Dictionary<int, int> cartItemDic = cart.Items.ToDictionary(i => i.ProductId, i => i.Quantity);

                bool inventoryUpdated = await _inventoryService.ReserveInventoryAsync(cartItemDic, userId);

                if (!inventoryUpdated)
                {
                    cart.StatusId = CartStatusIds.Active;
                    var failedDto = CartMappingExtensions.ToDto(cart);
                    _context.ChangeTracker.Clear();
                    return (false, failedDto); // uncommitted transaction rolls back on dispose
                }

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return (true, CartMappingExtensions.ToDto(cart));
            }
            catch(Exception ex)
            {
                _logger.LogError(ex,"Checkout failed for CartId: {cartId} and UserId: {userId}", cartId, userId);
                
                _context.ChangeTracker.Clear();

                return (false, (CartDto?)null);
            }
        }

        //private async Task<(bool, CartDto?)> ProcessUserCart2(Cart cart, int userId)
        //{
        //    await using var transaction = await _context.Database.BeginTransactionAsync();

        //    try
        //    {
        //        var productIds = cart.Items.Select(x => x.ProductId).Distinct().ToList();
        //        var inventories = await _inventoryService.GetInventoryByProductIds(productIds); // must be tracked
                
        //        var inventoryByProduct = inventories.ToDictionary(i => i.ProductId);
        //        var remaining = inventories.ToDictionary(i => i.ProductId, i => i.Quantity - i.ReservedQuantity);

        //        var now = DateTime.UtcNow;
        //        var toReserve = new List<(CartItem Item, Inventory Inv)>();
        //        bool anyUnavailable = false;

        //        // Pass 1: decide, without touching inventory
        //        foreach (var item in cart.Items)
        //        {
        //            item.UpdatedAt = now;
        //            item.UpdatedBy = userId;

        //            // Reservation still valid: nothing to do
        //            if (item.StatusId == CartItemStatusIds.Reserved && item.ReservationExpiresAt > now)
        //                continue;

        //            inventoryByProduct.TryGetValue(item.ProductId, out var inv);
        //            int available = remaining.GetValueOrDefault(item.ProductId, 0);

        //            if (inv != null && item.Quantity <= available)
        //            {
        //                remaining[item.ProductId] = available - item.Quantity;
        //                toReserve.Add((item, inv));
        //            }
        //            else
        //            {
        //                item.StatusId = CartItemStatusIds.Unavailable;
        //                item.UnavailableQuantity = inv != null
        //                    ? item.Quantity - Math.Max(available, 0)
        //                    : item.Quantity;
        //                anyUnavailable = true;
        //            }
        //        }

        //        if (anyUnavailable)
        //        {
        //            var failedDto = CartMappingExtensions.ToDto(cart);

        //            // Discard all pending in-memory changes (nothing was saved)
        //            _context.ChangeTracker.Clear();

        //            return (false, failedDto);
        //            // transaction disposes uncommitted, which rolls back
        //        }

        //        // Pass 2: apply reservations
        //        foreach (var (item, inv) in toReserve)
        //        {
        //            item.StatusId = CartItemStatusIds.Reserved;
        //            item.ReservationExpiresAt = now.AddMinutes(_reservationMinutes);
        //            item.UnavailableQuantity = 0;

        //            inv.ReservedQuantity += item.Quantity;
        //            inv.ModifiedBy = userId;
        //            inv.ModifiedDate = now;
        //        }

        //        cart.StatusId = CartStatusIds.CheckedOut;

        //        await _context.SaveChangesAsync();   // throws DbUpdateConcurrencyException if RowVersion changed
        //        await transaction.CommitAsync();

        //        return (true, CartMappingExtensions.ToDto(cart));
        //    }
        //    catch (Exception e)
        //    {
        //        _logger.LogError(e, "Failed to checkout cart {cartId} for user {userId}", cart.Id, userId);
        //        _context.ChangeTracker.Clear();      // don't leave dirty state on the scoped context
        //        throw;                               // dispose rolls back the transaction
        //    }
        //}
    }
}
