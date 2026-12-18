/// <summary>Refunded: what was already paid back for this order.</summary>
public record Order(string Id, string CustomerId, decimal Total, decimal Refunded, DateOnly Date);

public interface IOrders
{
    /// <summary>The order, or null when there is none with this id.</summary>
    Order Find(string orderId);
}
