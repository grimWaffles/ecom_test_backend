using Grpc.Core;
using Microsoft.AspNetCore.Authorization;
using OrderServiceGrpc.Authorization;
using OrderServiceGrpc.Helpers;
using OrderServiceGrpc.Models.Dtos;
using OrderServiceGrpc.Protos;
using OrderServiceGrpc.Services;
using System.Security.Claims;

namespace OrderServiceGrpc.GrpcServices
{
    [Authorize]
    public class CheckoutGrpcService : Protos.CheckoutService.CheckoutServiceBase
    {
        private readonly ICheckoutService _checkoutService;
        private readonly ILogger<CheckoutGrpcService> _logger;
        private readonly ITokenHelper _tokenHelper;

        public CheckoutGrpcService(ICheckoutService checkoutService, ILogger<CheckoutGrpcService> logger, ITokenHelper tokenHelper)
        {
            _checkoutService = checkoutService;
            _logger = logger;
            _tokenHelper = tokenHelper;
        }

        // -------------------- Checkout Cart --------------------
        [RequiresPermission("cart.update")]
        public override async Task<CheckoutCartResponse> CheckoutCart(CheckoutCartRequest request, ServerCallContext context)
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
            catch (RpcException re)
            {
                _logger.LogError(re, "RPC Exception when calling checkout");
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

        private int GetAuthenticatedUserId(ServerCallContext context)
        {
            int id = Convert.ToInt32(_tokenHelper.GetClaimValueFromToken("UserId"));

            if (id == 0)
                throw new RpcException(new Status(
                    StatusCode.Unauthenticated,
                    "Valid user authentication is required."));

            return id;
        }
    }
}
