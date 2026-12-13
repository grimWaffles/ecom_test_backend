using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using OrderServiceGrpc.Helpers.Converters;
using OrderServiceGrpc.Models.Dtos;
using OrderServiceGrpc.Models.Entities;
using OrderServiceGrpc.Protos;
using OrderServiceGrpc.Services;
using Google.Protobuf;
using System.Security.Claims;

namespace OrderServiceGrpc.GrpcServices
{
    public class CartGrpcService : Protos.CartService.CartServiceBase
    {
        private readonly ICartService _cartService;
        private readonly ICheckoutService _checkoutService;
        private readonly ILogger<CartGrpcService> _logger;

        public CartGrpcService(
            ICartService cartService,
            ICheckoutService checkoutService,
            ILogger<CartGrpcService> logger)
        {
            _cartService = cartService
                ?? throw new ArgumentNullException(nameof(cartService));

            _checkoutService = checkoutService
                ?? throw new ArgumentNullException(nameof(checkoutService));

            _logger = logger
                ?? throw new ArgumentNullException(nameof(logger));
        }

        // -------------------- Get All Carts --------------------

        public override async Task<GetAllCartsResponse> GetAllCarts(GetAllCartsRequest request, ServerCallContext context)
        {
            if (request.PageNumber < 1 || request.PageSize < 1)
                throw new RpcException(new Status(
                    StatusCode.InvalidArgument,
                    "Invalid pagination parameters."));

            try
            {
                PagedCartResult result = await _cartService.GetAllCarts(
                    request.PageNumber,
                    request.PageSize,
                    request.HasTrackChanges ? request.TrackChanges : true,
                    request.HasStatusId ? request.StatusId : CartStatusIds.Active);

                if (result == null)
                    throw new RpcException(new Status(
                        StatusCode.InvalidArgument,
                        "Invalid cart query parameters."));

                var response = new GetAllCartsResponse
                {
                    Page = result.Page,
                    PageSize = result.PageSize,
                    TotalCount = result.TotalCount,
                    TotalPages = result.TotalPages
                };

                response.Items.AddRange(result.Items.Select(MapCart));

                return response;
            }
            catch (RpcException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to retrieve carts.");

                throw new RpcException(new Status(
                    StatusCode.Internal,
                    "Failed to retrieve carts."));
            }
        }

        // -------------------- Get Cart By Cart ID --------------------

        public override async Task<CartResponse> GetCartByCartId(GetCartByCartIdRequest request, ServerCallContext context)
        {
            if (request.CartId < 1)
                throw new RpcException(new Status(
                    StatusCode.InvalidArgument,
                    "Invalid CartId."));

            try
            {
                var cart = await _cartService.GetCartByCartId(
                    request.CartId,
                    request.HasTrackChanges ? request.TrackChanges : true,
                    request.HasStatusId ? request.StatusId : CartStatusIds.Active);

                if (cart == null || cart.Id == 0)
                    throw new RpcException(new Status(
                        StatusCode.NotFound,
                        "Cart not found."));

                return new CartResponse
                {
                    Cart = MapCart(cart)
                };
            }
            catch (RpcException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Failed to retrieve cart. CartId: {CartId}",
                    request.CartId);

                throw new RpcException(new Status(
                    StatusCode.Internal,
                    "Failed to retrieve cart."));
            }
        }

        // -------------------- Get Cart By User ID --------------------

        public override async Task<CartResponse> GetCartByUserId(
            GetCartByUserIdRequest request,
            ServerCallContext context)
        {
            int userId = GetAuthenticatedUserId(context);

            if (request.UserId > 0 && request.UserId != userId)
                throw new RpcException(new Status(
                    StatusCode.PermissionDenied,
                    "You cannot access another user's cart."));

            try
            {
                var cart = await _cartService.GetCartByUserId(
                    userId,
                    request.HasTrackChanges ? request.TrackChanges : true,
                    request.HasStatusId ? request.StatusId : CartStatusIds.Active);

                if (cart == null || cart.Id == 0)
                    throw new RpcException(new Status(
                        StatusCode.NotFound,
                        "Cart not found."));

                return new CartResponse
                {
                    Cart = MapCart(cart)
                };
            }
            catch (RpcException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Failed to retrieve cart. UserId: {UserId}",
                    userId);

                throw new RpcException(new Status(
                    StatusCode.Internal,
                    "Failed to retrieve cart."));
            }
        }

        // -------------------- Modify Cart --------------------

        public override async Task<ModifyCartResponse> ModifyCart(
            ModifyCartRequest request,
            ServerCallContext context)
        {
            int userId = GetAuthenticatedUserId(context);

            if (request.Cart == null)
                throw new RpcException(new Status(
                    StatusCode.InvalidArgument,
                    "Cart data is required."));

            try
            {
                SaveCartDto cartDto = new SaveCartDto
                {
                    Id = request.Cart.Id,
                    Items = request.Cart.Items.Select(i =>
                        new SaveCartItemDto
                        {
                            ProductId = i.ProductId,
                            Quantity = i.Quantity
                        }).ToList()
                };

                var result = await _cartService.ModifyCart(
                    cartDto, userId);

                return new ModifyCartResponse
                {
                    Success = result.Item1,
                    Message = result.Item2,
                    Cart = result.Item3 == null
                        ? null
                        : MapCartEntity(result.Item3)
                };
            }
            catch (RpcException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Failed to modify cart. UserId: {UserId}",
                    userId);

                throw new RpcException(new Status(
                    StatusCode.Internal,
                    "Failed to modify cart."));
            }
        }

        // -------------------- Checkout Cart --------------------

        public override async Task<CheckoutCartResponse> CheckoutCart(
            CheckoutCartRequest request,
            ServerCallContext context)
        {
            int userId = GetAuthenticatedUserId(context);

            if (request.CartId < 1)
                throw new RpcException(new Status(
                    StatusCode.InvalidArgument,
                    "Invalid CartId."));

            try
            {
                var result = await _checkoutService.CheckoutCartAsync(request.CartId, userId);

                var response = new CheckoutCartResponse
                {
                    Success = result.Item1,
                    Message = result.Item1
                        ? "Cart checked out successfully."
                        : "Cart checkout failed."
                };

                if (result.Item2 != null)
                {
                    response.CartId = result.Item2.Id;
                }

                return response;
            }
            catch (RpcException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Failed to checkout cart. CartId: {CartId}, UserId: {UserId}",
                    request.CartId, userId);

                throw new RpcException(new Status(
                    StatusCode.Internal,
                    "Failed to checkout cart."));
            }
        }

        // -------------------- Mapping Methods --------------------

        private static Protos.Cart MapCart(CartDto dto)
        {
            var cart = new Protos.Cart
            {
                Id = dto.Id,
                UserId = dto.UserId,
                StatusId = dto.StatusId,
                CreatedAt = Timestamp.FromDateTime(
                    DateTime.SpecifyKind(dto.CreatedAt, DateTimeKind.Utc)),
                CreatedBy = dto.CreatedBy
            };

            if (dto.StatusName != null)
                cart.StatusName = dto.StatusName;

            if (dto.UpdatedAt.HasValue)
            {
                cart.UpdatedAt = Timestamp.FromDateTime(
                    DateTime.SpecifyKind(
                        dto.UpdatedAt.Value, DateTimeKind.Utc));
            }

            if (dto.UpdatedBy.HasValue)
                cart.UpdatedBy = dto.UpdatedBy.Value;

            cart.Items.AddRange(dto.Items.Select(MapCartItem));

            return cart;
        }

        private static Protos.CartItem MapCartItem(CartItemDto dto)
        {
            var item = new Protos.CartItem
            {
                Id = dto.Id,
                CartId = dto.CartId,
                ProductId = dto.ProductId,
                Quantity = dto.Quantity,
                UnitPrice = dto.UnitPrice.ToString(
                    System.Globalization.CultureInfo.InvariantCulture),
                ReservationExpiresAt = Timestamp.FromDateTime(
                    DateTime.SpecifyKind(
                        dto.ReservationExpiresAt, DateTimeKind.Utc)),
                StatusId = dto.StatusId,
                CreatedAt = Timestamp.FromDateTime(
                    DateTime.SpecifyKind(dto.CreatedAt, DateTimeKind.Utc)),
                CreatedBy = dto.CreatedBy,
                UnavailableQuantity = dto.UnavailableQuantity
            };

            if (dto.StatusName != null)
                item.StatusName = dto.StatusName;

            if (dto.UpdatedAt.HasValue)
            {
                item.UpdatedAt = Timestamp.FromDateTime(
                    DateTime.SpecifyKind(
                        dto.UpdatedAt.Value, DateTimeKind.Utc));
            }

            if (dto.UpdatedBy.HasValue)
                item.UpdatedBy = dto.UpdatedBy.Value;

            return item;
        }

        // Used when ModifyCart returns a Cart entity.
        // Adapt this method if your entity navigation properties differ.
        private static Protos.Cart MapCartEntity(Models.Entities.Cart entity)
        {
            var dto = CartMappingExtensions.ToDto(entity);
            return MapCart(dto);
        }

        // -------------------- Authentication --------------------

        private static int GetAuthenticatedUserId(
            ServerCallContext context)
        {
            var userId = context.GetHttpContext()
                .User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            if (!int.TryParse(userId, out int id) || id < 1)
                throw new RpcException(new Status(
                    StatusCode.Unauthenticated,
                    "Valid user authentication is required."));

            return id;
        }
    }

}
