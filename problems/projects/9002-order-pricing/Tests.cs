public static class TaskTests
{
    public static decimal Run(Order order, Customer[] customers, Coupon[] coupons, DateOnly today) =>
        new PricingService(new Customers(customers), new Coupons(coupons)).TotalFor(order, today);

    class Customers(Customer[] all) : ICustomerRepository
    {
        public Customer Find(string id) => all.FirstOrDefault(c => c.Id == id);
    }

    class Coupons(Coupon[] all) : ICouponRepository
    {
        public Coupon Find(string code) => all.FirstOrDefault(c => c.Code == code);
    }
}
