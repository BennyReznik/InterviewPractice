/// <summary>PercentOff: 20 means 20% off. The coupon still works on the day in LastDay.</summary>
public record Coupon(string Code, decimal PercentOff, decimal MinimumSubtotal, DateOnly LastDay);

public interface ICouponRepository
{
    /// <summary>The coupon, or null when there is none with this code.</summary>
    Coupon Find(string code);
}
