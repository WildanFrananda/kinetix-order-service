namespace Kinetix.OrderService.DTOs.Responses;

public record OrderItemResponse(
    Guid Id,
    string ProductId,
    string ProductTitle,
    decimal UnitPrice,
    int Quantity,
    decimal LineSubtotal,
    string? ImageUrl = null,
    string? MerchantStoreName = null
);
