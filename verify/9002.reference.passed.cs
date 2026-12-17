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
        if (order.Lines.Count == 0) return 0;
        decimal subtotal = order.Lines.Sum(LineTotal);
        decimal discounted = subtotal - Math.Max(GoldDiscount(order, subtotal), CouponDiscount(order, subtotal, today));
        decimal shipping = discounted >= FreeShippingFrom ? 0 : ShippingCost;
        return Math.Round(discounted + shipping, 2, MidpointRounding.AwayFromZero);
    }

    private static decimal LineTotal(OrderLine line)
    {
        decimal price = line.Quantity * line.UnitPrice;
        return line.Quantity >= 10 ? price * 0.95m : price;
    }

    private decimal GoldDiscount(Order order, decimal subtotal) =>
        _customers.Find(order.CustomerId)?.Level == CustomerLevel.Gold ? subtotal * 0.10m : 0;

    private decimal CouponDiscount(Order order, decimal subtotal, DateOnly today)
    {
        if (order.CouponCode is null) return 0;
        var coupon = _coupons.Find(order.CouponCode);
        if (coupon is null || today > coupon.LastDay || subtotal < coupon.MinimumSubtotal) return 0;
        return subtotal * coupon.PercentOff / 100;
    }
}
