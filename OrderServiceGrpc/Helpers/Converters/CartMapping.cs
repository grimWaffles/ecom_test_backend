using OrderServiceGrpc.Models.Dtos;
using OrderServiceGrpc.Models.Entities;

namespace OrderServiceGrpc.Helpers.Converters
{
    public static class CartMappingExtensions
    {
        public static CartStatusDto ToDto(this CartStatus entity) =>
            new()
            {
                Id = entity.Id,
                CartStatusName = entity.CartStatusName
            };

        public static CartItemStatusDto ToDto(this CartItemStatus entity) =>
            new()
            {
                Id = entity.Id,
                CartItemStatusName = entity.CartItemStatusName
            };

        public static CartItemDto ToDto(this CartItem entity) =>
            new()
            {
                Id = entity.Id,
                CartId = entity.CartId,
                ProductId = entity.ProductId,
                Quantity = entity.Quantity,
                UnitPrice = entity.UnitPrice,
                ReservationExpiresAt = entity.ReservationExpiresAt,
                StatusId = entity.StatusId,
                StatusName = entity.Status?.CartItemStatusName,
                CreatedAt = entity.CreatedAt,
                CreatedBy = entity.CreatedBy,
                UpdatedAt = entity.UpdatedAt,
                UpdatedBy = entity.UpdatedBy,
                UnavailableQuantity = entity.UnavailableQuantity
            };

        // Items are filtered by the CartItem query filter (soft delete) when loaded with Include
        public static CartDto ToDto(Cart cart)
        {
            return new CartDto
            {
                Id = cart.Id,
                UserId = cart.UserId,
                StatusId = cart.StatusId,
                StatusName = cart.Status?.CartStatusName,
                CreatedAt = cart.CreatedAt,
                CreatedBy = cart.CreatedBy,
                UpdatedAt = cart.UpdatedAt,
                UpdatedBy = cart.UpdatedBy,

                Items = cart.Items?.Select(i => new CartItemDto
                {
                    Id = i.Id,
                    CartId = i.CartId,
                    ProductId = i.ProductId,
                    Quantity = i.Quantity,
                    UnitPrice = i.UnitPrice,
                    ReservationExpiresAt = i.ReservationExpiresAt,
                    StatusId = i.StatusId,
                    StatusName = i.Status?.CartItemStatusName,
                    CreatedAt = i.CreatedAt,
                    CreatedBy = i.CreatedBy,
                    UpdatedAt = i.UpdatedAt,
                    UpdatedBy = i.UpdatedBy,
                    UnavailableQuantity = i.UnavailableQuantity
                }).ToList() ?? new List<CartItemDto>()
            };
        }

        public static Cart ToEntity(CartDto dto)
        {
            return new Cart
            {
                Id = dto.Id,
                UserId = dto.UserId,
                StatusId = dto.StatusId,
                CreatedAt = dto.CreatedAt,
                CreatedBy = dto.CreatedBy,
                UpdatedAt = dto.UpdatedAt,
                UpdatedBy = dto.UpdatedBy,

                Items = dto.Items?.Select(i => new CartItem
                {
                    Id = i.Id,
                    CartId = i.CartId,
                    ProductId = i.ProductId,
                    Quantity = i.Quantity,
                    UnitPrice = i.UnitPrice,
                    ReservationExpiresAt = i.ReservationExpiresAt,
                    StatusId = i.StatusId,
                    CreatedAt = i.CreatedAt,
                    CreatedBy = i.CreatedBy,
                    UpdatedAt = i.UpdatedAt,
                    UpdatedBy = i.UpdatedBy,
                    UnavailableQuantity = i.UnavailableQuantity
                }).ToList() ?? new List<CartItem>()
            };
        }

        //SaveCartDto and SaveCartItemDto
        public static CartItem SaveCartItemDtoToEntity(this SaveCartItemDto x) =>
            new()
            {
                Id = 0,
                CartId = 0,
                ProductId = x.ProductId,
                Quantity = x.Quantity,
                UnitPrice = 0,
                ReservationExpiresAt = DateTime.UtcNow,
                StatusId = 0,
                IsDeleted = false,
            };

        public static Cart SaveCartDtoToEntity(this SaveCartDto x) =>
            new()
            {
                Id = x.Id,
                UserId = 0,
                StatusId = 0,
                IsDeleted = false,
                Items = x.Items.Select(i => i.SaveCartItemDtoToEntity()).ToList()
            };
    }
}
