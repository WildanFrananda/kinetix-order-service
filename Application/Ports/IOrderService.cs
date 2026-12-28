using Kinetix.OrderService.Application.Results;
using Kinetix.OrderService.Domain.Enums;
using Kinetix.OrderService.DTOs.Requests;
using Kinetix.OrderService.DTOs.Responses;

namespace Kinetix.OrderService.Application.Ports;

public interface IOrderService {
    Task<OrderResponse> CheckoutAsync(string customerPrincipalId, CheckoutRequest request, string? idempotencyKey);
    Task<CheckoutQuoteResponse> QuoteCheckoutAsync(string customerPrincipalId, CheckoutQuoteRequest request);
    Task<OrderResponse?> GetOrderByIdAsync(Guid orderId);
    Task<OrderResponse?> GetOrderByNumberAsync(string orderNumber);
    Task<CustomerOrderPage> GetCustomerOrdersAsync(string customerPrincipalId, OrderStatus? status, int page, int pageSize);
    Task<OrderChangePage> OrdersChangedSinceAsync(DateTime? updatedThrough, string lastOrderNumber, int limit);
    Task<OrderChangePage> OrdersChangedAfterAsync(ulong transactionId, string lastOrderNumber, int limit);
}
