public enum CustomerLevel { Standard, Gold }

public record Customer(string Id, string Name, CustomerLevel Level);

public interface ICustomerRepository
{
    /// <summary>The customer, or null when there is none with this id.</summary>
    Customer Find(string id);
}
