namespace Kinetix.OrderService.DTOs.Requests;

public record CheckoutQuoteRequest(
    string? ShippingAddress,
    string? VoucherCode = null,
    string? ShippingServiceTier = null
);
