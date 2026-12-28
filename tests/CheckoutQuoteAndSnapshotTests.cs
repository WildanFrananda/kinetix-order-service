using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using Kinetix.OrderService.Application.Checkout;
using Kinetix.OrderService.Application.Exceptions;
using Kinetix.OrderService.Application.Ports;
using Kinetix.OrderService.Application.Products;
using Kinetix.OrderService.Application.Results;
using Kinetix.OrderService.Domain.Entities;
using Kinetix.OrderService.DTOs.Requests;
using Kinetix.OrderService.Infrastructure.Http;
using Kinetix.OrderService.Infrastructure.Persistence;
using OrderApplicationService = Kinetix.OrderService.Application.Services.OrderService;

namespace Kinetix.OrderService.Tests;

public class CheckoutQuoteAndSnapshotTests {
    private const string Customer = "9f1d4a3e-1c62-4d0a-9a7b-2f5c8e0b41d7";
    private const string Merchant = "3aa957c8-b802-4d58-b9fc-f7b76ce60fa3";
    private static readonly MapPoint Store = new(-6.1754, 106.8272);
    private static readonly MapPoint Home = new(-6.2088, 106.8456);

    private static OrderDbContext NewDb() =>
        new(new DbContextOptionsBuilder<OrderDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options);

    private static (
        OrderApplicationService Service,
        OrderDbContext Db,
        Mock<IEscrowClient> Escrow,
        Mock<IStockClient> Stock,
        Mock<IFulfillmentClient> Fulfillment
    ) BuildService(string storeName = "Kinetix Flagship", string imageUrl = "https://cdn.kinetix.test/p1.webp") {
        var db = NewDb();
        var cart = new Mock<ICartService>();
        cart.Setup(c => c.GetCartAsync(Customer)).ReturnsAsync(new CustomerCart(Customer) {
            AppliedVoucherCode = "HEMAT20",
            Items = [
                new CartItem {
                    ProductId = "PROD-1",
                    ProductTitle = "Kinetix Runner",
                    UnitPrice = 100000m,
                    Quantity = 2,
                    CategoryId = "shoes",
                    MerchantPrincipalId = Merchant,
                    ImageUrl = imageUrl,
                    MerchantStoreName = storeName,
                }
            ]
        });

        var catalog = new Mock<IProductDirectory>();
        catalog.Setup(p => p.GetProductAsync("PROD-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CatalogProduct("PROD-1", Merchant, "Kinetix Runner", 100000m, "shoes", 500, imageUrl));

        var merchants = new Mock<IMerchantStanding>();
        merchants.Setup(m => m.MaySellAsync(Merchant, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        merchants.Setup(m => m.GetStoreNameAsync(Merchant, It.IsAny<CancellationToken>())).ReturnsAsync(storeName);

        var shipping = new Mock<IShippingClient>();
        shipping.Setup(s => s.EstimateShippingOptionsAsync(
            It.IsAny<double>(), It.IsAny<double>(), It.IsAny<double>(), It.IsAny<double>(),
            It.IsAny<long>(), It.IsAny<string>()
        )).ReturnsAsync(new EstimateShippingResult(4.5, [
            new ShippingOptionResult("KINETIX_INSTANT", "Kinetix Express Instant", 4.5, "1 - 2 Jam", true, null),
            new ShippingOptionResult("KINETIX_REGULAR", "Kinetix Regular Freight", 4.5, "1 - 3 Hari", true, null),
            new ShippingOptionResult("KINETIX_CARGO", "Kinetix Cargo Heavy", 4.5, "3 - 5 Hari", false, "Cargo >= 10kg"),
        ]));

        var pricing = new Mock<IPricingClient>();
        pricing.Setup(p => p.QuoteShippingAsync(It.IsAny<IReadOnlyList<ShippingJourney>>()))
            .ReturnsAsync((IReadOnlyList<ShippingJourney> journeys) => [
                .. journeys.Select(j => new QuotedShippingResult(
                    j.ServiceTier,
                    j.ServiceTier == "KINETIX_INSTANT" ? 18000m : 9000m,
                    true
                ))
            ]);
        pricing.Setup(p => p.CalculatePriceAsync(
            It.IsAny<string?>(),
            It.IsAny<IReadOnlyList<PriceLine>>(),
            It.IsAny<ShippingJourney?>(),
            It.IsAny<string>()
        )).ReturnsAsync((string? voucher, IReadOnlyList<PriceLine> _, ShippingJourney? journey, string _) => {
            decimal baseFee = journey?.ServiceTier == "KINETIX_INSTANT" ? 18000m : 9000m;
            decimal discount = voucher == "HEMAT20" ? 20000m : 0m;
            return new PriceCalculationResult(
                200000m,
                discount,
                baseFee,
                0m,
                baseFee,
                200000m - discount + baseFee,
                [new PricedLine("PROD-1", 2, null, 100000m, 200000m)],
                voucher == "HEMAT20" ? "HEMAT20" : null
            );
        });

        var addresses = new Mock<IAddressDirectory>();
        addresses.Setup(a => a.PickupPointAsync(Merchant)).ReturnsAsync(Store);

        var geocoder = new Mock<IAddressGeocoder>();
        geocoder.Setup(g => g.PlaceAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(AddressPlacement.Placed(Home));

        var stock = new Mock<IStockClient>();
        stock.Setup(c => c.ReserveStockAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>()))
            .ReturnsAsync(StepResult.Ok());
        var voucherClient = new Mock<IVoucherQuotaClient>();
        voucherClient.Setup(c => c.RedeemVoucherAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(StepResult.Ok());
        var flash = new Mock<IFlashSaleClient>();
        flash.Setup(c => c.AllocateAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>()))
            .ReturnsAsync(StepResult.Ok());
        var escrow = new Mock<IEscrowClient>();
        escrow.Setup(c => c.CreateHoldAsync(
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(),
            It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<decimal>()
        )).ReturnsAsync(StepResult.Ok());
        var policy = CompensationPolicies.Standard();
        var fulfillment = new Mock<IFulfillmentClient>();
        fulfillment.Setup(c => c.CreateTaskAsync(
            It.IsAny<string>(),
            It.IsAny<string>(),
            It.IsAny<IReadOnlyList<FulfillmentLine>>()
        )).ReturnsAsync(new FulfillmentCreated(StepResult.Ok(), "901"));
        fulfillment.Setup(c => c.CancelTaskAsync(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(StepResult.Ok());

        var sagaRunner = new CheckoutSagaRunner(
            db,
            voucherClient.Object,
            flash.Object,
            stock.Object,
            escrow.Object,
            fulfillment.Object,
            new FakeSagaLeaseStore(db, policy),
            policy,
            new RequestIdAccessor(new HttpContextAccessor()),
            NullLogger<CheckoutSagaRunner>.Instance
        );

        var service = new OrderApplicationService(
            db,
            cart.Object,
            catalog.Object,
            merchants.Object,
            pricing.Object,
            shipping.Object,
            addresses.Object,
            geocoder.Object,
            sagaRunner,
            NullLogger<OrderApplicationService>.Instance
        );

        return (service, db, escrow, stock, fulfillment);
    }

    [Fact]
    public async Task QuoteCheckoutAsync_ReturnsAllTiersAndSelectedTotalsWithoutAnyMutations() {
        var (service, db, escrow, stock, fulfillment) = BuildService();

        var quote = await service.QuoteCheckoutAsync(
            Customer,
            new CheckoutQuoteRequest("Jl. Sudirman No. 45, Jakarta", null, null)
        );

        Assert.Equal(Merchant, quote.MerchantPrincipalId);
        Assert.Equal("Kinetix Flagship", quote.MerchantStoreName);
        Assert.Equal("KINETIX_REGULAR", quote.SelectedServiceTier);
        Assert.Equal(200000m, quote.Subtotal);
        Assert.Equal(20000m, quote.DiscountAmount);
        Assert.Equal("HEMAT20", quote.AppliedVoucher);
        Assert.Equal(9000m, quote.FinalShippingFee);
        Assert.Equal(189000m, quote.FinalTotal);
        Assert.Equal(1000L, quote.ParcelWeightGrams);
        Assert.Equal(3, quote.Tiers.Count);

        var instant = quote.Tiers.Single(t => t.ServiceTier == "KINETIX_INSTANT");
        Assert.True(instant.IsAvailable);
        Assert.Equal(18000m, instant.BaseShippingFee);
        Assert.Equal(198000m, instant.EstimatedFinalTotal);

        var cargo = quote.Tiers.Single(t => t.ServiceTier == "KINETIX_CARGO");
        Assert.False(cargo.IsAvailable);
        Assert.Equal("Cargo >= 10kg", cargo.UnavailableReason);
        Assert.Null(cargo.BaseShippingFee);
        Assert.Null(cargo.EstimatedFinalTotal);

        Assert.Empty(db.Orders);
        Assert.Empty(db.CheckoutSagas);
        escrow.Verify(e => e.CreateHoldAsync(
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(),
            It.IsAny<decimal>(), It.IsAny<decimal>(), It.IsAny<decimal>()
        ), Times.Never);
        stock.Verify(s => s.ReserveStockAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>()), Times.Never);
        fulfillment.Verify(f => f.CreateTaskAsync(
            It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<FulfillmentLine>>()
        ), Times.Never);
    }

    [Fact]
    public async Task QuoteCheckoutAsync_HonorsRequestedTier() {
        var (service, _, _, _, _) = BuildService();

        var quote = await service.QuoteCheckoutAsync(
            Customer,
            new CheckoutQuoteRequest("Jl. Sudirman No. 45, Jakarta", "HEMAT20", "KINETIX_INSTANT")
        );

        Assert.Equal("KINETIX_INSTANT", quote.SelectedServiceTier);
        Assert.Equal(18000m, quote.FinalShippingFee);
        Assert.Equal(198000m, quote.FinalTotal);
    }

    [Fact]
    public async Task QuoteCheckoutAsync_RefusesBlankShippingAddress() {
        var (service, _, _, _, _) = BuildService();

        var ex = await Assert.ThrowsAsync<RecipientMissingException>(() =>
            service.QuoteCheckoutAsync(Customer, new CheckoutQuoteRequest("   "))
        );

        Assert.Equal("shippingAddress", ex.Field);
    }

    [Fact]
    public async Task CheckoutAsync_PersistsAndReturnsItemImageUrlAndMerchantStoreName() {
        var (service, db, _, _, _) = BuildService(
            storeName: "Kinetix Official",
            imageUrl: "https://cdn.kinetix.test/runner.webp"
        );

        var order = await service.CheckoutAsync(
            Customer,
            new CheckoutRequest("Jl. Sudirman No. 45, Jakarta", null, "KINETIX_REGULAR", "Buyer", "08120000000"),
            "quote-snap-key-1"
        );

        var item = Assert.Single(order.Items);
        Assert.Equal("https://cdn.kinetix.test/runner.webp", item.ImageUrl);
        Assert.Equal("Kinetix Official", item.MerchantStoreName);

        var persisted = await db.OrderItems.SingleAsync();
        Assert.Equal("https://cdn.kinetix.test/runner.webp", persisted.ImageUrl);
        Assert.Equal("Kinetix Official", persisted.MerchantStoreName);
    }
}
