using ApiGateway.Models.Dtos;
using ApiGateway.Protos;
using Grpc.Core;

namespace API_Gateway.Grpc
{
    public interface ICartGrpcClient
    {
        Task<GetAllCartsResponse> GetAllCartsAsync(
            int pageNumber,
            int pageSize,
            bool trackChanges = true,
            int statusId = CartStatusIds.Active);

        Task<CartResponse> GetCartByCartIdAsync(
            int cartId,
            bool trackChanges = true,
            int statusId = CartStatusIds.Active);

        Task<CartResponse> GetCartByUserIdAsync(
            int userId,
            bool trackChanges = true,
            int statusId = CartStatusIds.Active);

        Task<ModifyCartResponse> ModifyCartAsync(
            int userId,
            SaveCartDto dto);

        Task<CheckoutCartResponse> CheckoutCartAsync(
            int userId,
            int cartId);

        Task<TestCartResult> TestCartServiceHealth();
    }


    public class CartGrpcClient : ICartGrpcClient
    {
        private readonly CartService.CartServiceClient _client;
        private readonly ILogger<CartGrpcClient> _logger;

        public CartGrpcClient(
            CartService.CartServiceClient grpcClient,
            ILogger<CartGrpcClient> logger)
        {
            _logger = logger;
            _client = grpcClient;
        }

        public async Task<GetAllCartsResponse> GetAllCartsAsync(
            int pageNumber,
            int pageSize,
            bool trackChanges = true,
            int statusId = CartStatusIds.Active)
        {
            try
            {
                var request = new GetAllCartsRequest
                {
                    PageNumber = pageNumber,
                    PageSize = pageSize,
                    TrackChanges = trackChanges,
                    StatusId = statusId
                };

                return await _client.GetAllCartsAsync(request);
            }
            catch (RpcException e)
            {
                _logger.LogError(e,
                    "RPC error while retrieving carts. Page: {Page}, PageSize: {PageSize}",
                    pageNumber, pageSize);
                return null;
            }
            catch (Exception e)
            {
                _logger.LogError(e,
                    "Error while retrieving carts. Page: {Page}, PageSize: {PageSize}",
                    pageNumber, pageSize);
                return null;
            }
        }

        public async Task<CartResponse> GetCartByCartIdAsync(
            int cartId,
            bool trackChanges = true,
            int statusId = CartStatusIds.Active)
        {
            try
            {
                var request = new GetCartByCartIdRequest
                {
                    CartId = cartId,
                    TrackChanges = trackChanges,
                    StatusId = statusId
                };

                return await _client.GetCartByCartIdAsync(request);
            }
            catch (RpcException e)
            {
                _logger.LogError(e,
                    "RPC error while retrieving cart. CartId: {CartId}",
                    cartId);
                return null;
            }
            catch (Exception e)
            {
                _logger.LogError(e,
                    "Error while retrieving cart. CartId: {CartId}",
                    cartId);
                return null;
            }
        }

        public async Task<CartResponse> GetCartByUserIdAsync(
            int userId,
            bool trackChanges = true,
            int statusId = CartStatusIds.Active)
        {
            try
            {
                var request = new GetCartByUserIdRequest
                {
                    UserId = userId,
                    TrackChanges = trackChanges,
                    StatusId = statusId
                };

                return await _client.GetCartByUserIdAsync(request);
            }
            catch (RpcException e)
            {
                _logger.LogError(e,
                    "RPC error while retrieving cart. UserId: {UserId}",
                    userId);
                return null;
            }
            catch (Exception e)
            {
                _logger.LogError(e,
                    "Error while retrieving cart. UserId: {UserId}",
                    userId);
                return null;
            }
        }

        public async Task<ModifyCartResponse> ModifyCartAsync(
            int userId,
            SaveCartDto dto)
        {
            try
            {
                var request = new ModifyCartRequest
                {
                    Cart = new SaveCart
                    {
                        Id = dto.Id
                    }
                };

                request.Cart.Items.AddRange(
                    dto.Items.Select(i => new SaveCartItem
                    {
                        ProductId = i.ProductId,
                        Quantity = i.Quantity
                    }));

                return await _client.ModifyCartAsync(request);
            }
            catch (RpcException e)
            {
                _logger.LogError(e,
                    "RPC error while modifying cart. UserId: {UserId}",
                    userId);
                return null;
            }
            catch (Exception e)
            {
                _logger.LogError(e,
                    "Error while modifying cart. UserId: {UserId}",
                    userId);
                return null;
            }
        }

        public async Task<CheckoutCartResponse> CheckoutCartAsync(
            int userId,
            int cartId)
        {
            try
            {
                var request = new CheckoutCartRequest
                {
                    CartId = cartId
                };

                return await _client.CheckoutCartAsync(request);
            }
            catch (RpcException e)
            {
                _logger.LogError(e,
                    "RPC error while checking out cart. CartId: {CartId}, UserId: {UserId}",
                    cartId, userId);
                return null;
            }
            catch (Exception e)
            {
                _logger.LogError(e,
                    "Error while checking out cart. CartId: {CartId}, UserId: {UserId}",
                    cartId, userId);
                return null;
            }
        }

        public async Task<TestCartResult> TestCartServiceHealth()
        {
            try
            {
                return await _client.TestCartFunctionsAsync(
                    new Google.Protobuf.WellKnownTypes.Empty());
            }
            catch (RpcException e)
            {
                _logger.LogError(e,
                    "RPC error while testing Cart service.");
                return null;
            }
            catch (Exception e)
            {
                _logger.LogError(e,
                    "Error while testing Cart service.");
                return null;
            }
        }
    }

}
