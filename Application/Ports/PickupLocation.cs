namespace Kinetix.OrderService.Application.Ports;

public record PickupLocation(MapPoint Point, string StoreName, string AddressText);
