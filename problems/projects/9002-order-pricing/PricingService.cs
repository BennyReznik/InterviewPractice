public class PricingService
{
    private const decimal ShippingCost = 5m;
    private const decimal FreeShippingFrom = 100m;

    private readonly ICustomerRepository _customers;
    private readonly ICouponRepository _coupons;

    public PricingService(ICustomerRepository customers, ICouponRepository coupons)
    {
        _customers = customers;
        _coupons = coupons;
    }

    /// <summary>What the customer pays for the order, including shipping.</summary>
    public decimal TotalFor(Order order, DateOnly today)
    {
        throw new NotImplementedException();
    }
}
