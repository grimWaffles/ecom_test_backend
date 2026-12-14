

using API_Gateway.AuthHandlers.PolicyProviders;
using API_Gateway.Filters;
using API_Gateway.Grpc;
using ApiGateway.Protos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace API_Gateway.Controllers
{
    [ApiController]
    [Route("api/checkout")]
    [ServiceFilter(typeof(RequirePermissionFilter))]
    [Authorize]
    public class CheckoutController : ControllerBase
    {
        private readonly ICheckoutGrpcClient _grpcClient;

        public CheckoutController(ICheckoutGrpcClient grpcClient)
        {
            _grpcClient = grpcClient;    
        }

        // -------------------- Checkout Cart --------------------

        [HttpPost("{cartId:int}")]
        [RequiresPermission("cart.checkout")]
        public async Task<IActionResult> CheckoutCart(int cartId)
        {
            if (cartId < 1)
                return BadRequest("Invalid CartId.");

            int userId = GetUserId();

            var response = await _grpcClient.CheckoutCartAsync(
                userId, cartId);

            if (response == null)
                return StatusCode(500, "Failed to checkout cart.");

            return response.Success
                ? Ok(response)
                : BadRequest(response.Message);
        }

        private int GetUserId()
        {
            var claim = User.FindFirst(ClaimTypes.NameIdentifier);

            if (claim == null ||
                !int.TryParse(claim.Value, out int userId))
            {
                throw new UnauthorizedAccessException(
                    "User ID not found in token.");
            }

            return userId;
        }
    }
}
