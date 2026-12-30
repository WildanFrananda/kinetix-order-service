namespace Kinetix.OrderService.Application.Ports;

public interface IAddressDirectory {
    Task<MapPoint?> PickupPointAsync(string merchantPrincipalId);

    Task<MapPoint?> DeliveryPointAsync(string customerPrincipalId);

    async Task<PickupLocation?> PickupLocationAsync(string merchantPrincipalId) {
        var point = await PickupPointAsync(merchantPrincipalId);
        return point is null ? null : new PickupLocation(point, string.Empty, string.Empty);
    }
}
