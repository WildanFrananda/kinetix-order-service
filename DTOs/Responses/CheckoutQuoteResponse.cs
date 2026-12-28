namespace Kinetix.OrderService.DTOs.Responses;

public record ShippingTierQuoteResponse(
    string ServiceTier,
    string ServiceName,
    string EstimatedDeliveryTime,
    double DistanceKm,
    bool IsAvailable,
    string? UnavailableReason,
    decimal? BaseShippingFee,
    decimal? EstimatedFinalTotal
);

public record CheckoutQuoteResponse(
    string MerchantPrincipalId,
    string? MerchantStoreName,
    decimal Subtotal,
    decimal DiscountAmount,
    string? AppliedVoucher,
    string SelectedServiceTier,
    decimal BaseShippingFee,
    decimal ShippingDiscount,
    decimal FinalShippingFee,
    decimal FinalTotal,
    double DistanceKm,
    long ParcelWeightGrams,
    List<ShippingTierQuoteResponse> Tiers
);
