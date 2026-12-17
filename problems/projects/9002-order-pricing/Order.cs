public record OrderLine(string Sku, int Quantity, decimal UnitPrice);

/// <summary>CouponCode is null when the customer didn't enter one.</summary>
public record Order(string CustomerId, List<OrderLine> Lines, string CouponCode = null);
