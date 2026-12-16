using ApiGateway.Protos;
using Grpc.Core;

namespace API_Gateway.Grpc
{
    public interface ICheckoutGrpcClient
    {
        Task<CheckoutCartResponse> CheckoutCartAsync(int userId, int cartId);
    }

    public class CheckoutGrpcClient : ICheckoutGrpcClient
    {
        private readonly CheckoutService.CheckoutServiceClient _client;
        private readonly ILogger<CheckoutGrpcClient> _logger;

        public CheckoutGrpcClient(ILogger<CheckoutGrpcClient> logger, CheckoutService.CheckoutServiceClient serviceClient)
        {
            _client = serviceClient;
            _logger = logger;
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
    }
}
