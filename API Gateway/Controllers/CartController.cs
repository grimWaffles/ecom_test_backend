using API_Gateway.AuthHandlers.PolicyProviders;
using API_Gateway.Filters;
using API_Gateway.Grpc;
using ApiGateway.Models.Dtos;
using ApiGateway.Protos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace API_Gateway.Controllers
{

    [ApiController]
    [Route("api/carts")]
    [ServiceFilter(typeof(RequirePermissionFilter))]
    [Authorize]
    public class CartController : ControllerBase
    {
        private readonly ICartGrpcClient _grpcClient;

        public CartController(ICartGrpcClient grpcClient)
        {
            _grpcClient = grpcClient;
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

        // -------------------- Get All Carts --------------------

        [HttpGet]
        [RequiresPermission("cart.view")]
        public async Task<IActionResult> GetAllCarts(
            [FromQuery] int pageNumber = 1,
            [FromQuery] int pageSize = 10,
            [FromQuery] int statusId = CartStatusIds.Active)
        {
            if (pageNumber < 1 || pageSize < 1 || statusId < 1)
                return BadRequest("Invalid pagination or status parameters.");

            var response = await _grpcClient.GetAllCartsAsync(
                pageNumber, pageSize, false, statusId);

            return response != null
                ? Ok(response)
                : StatusCode(500, "Failed to retrieve carts.");
        }

        // -------------------- Get Cart By Cart ID --------------------

        [HttpGet("{cartId:int}")]
        [RequiresPermission("cart.view")]
        public async Task<IActionResult> GetCartByCartId(int cartId)
        {
            if (cartId < 1)
                return BadRequest("Invalid CartId.");

            var response = await _grpcClient.GetCartByCartIdAsync(
                cartId, false);

            if (response == null)
                return StatusCode(500, "Failed to retrieve cart.");

            if (response.Cart == null || response.Cart.Id == 0)
                return NotFound("Cart not found.");

            return Ok(response.Cart);
        }

        // -------------------- Get Cart By User ID --------------------

        [HttpGet("user")]
        [RequiresPermission("cart.view")]
        public async Task<IActionResult> GetCartByUserId()
        {
            int userId = GetUserId();

            var response = await _grpcClient.GetCartByUserIdAsync(
                userId, false);

            if (response == null)
                return StatusCode(500, "Failed to retrieve cart.");

            if (response.Cart == null || response.Cart.Id == 0)
                return NotFound("Cart not found.");

            return Ok(response.Cart);
        }

        // -------------------- Modify Cart --------------------

        [HttpPost("modify")]
        [RequiresPermission("cart.modify")]
        public async Task<IActionResult> ModifyCart(
            [FromBody] SaveCartDto dto)
        {
            if (dto == null)
                return BadRequest("Cart data is required.");

            int userId = GetUserId();

            var response = await _grpcClient.ModifyCartAsync(
                userId, dto);

            if (response == null)
                return StatusCode(500, "Failed to modify cart.");

            return response.Success
                ? Ok(response)
                : BadRequest(response.Message);
        }

        // -------------------- Checkout Cart --------------------

        [HttpPost("checkout/{cartId:int}")]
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
    }

}
