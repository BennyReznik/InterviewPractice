public enum Category { Billing, Delivery, Account, Other }

public record Ticket(Category Category, int Priority);

/// <summary>The feature under test: a model call with a prompt that sorts a customer's message. It can throw, or return null.</summary>
public interface ITicketSorter
{
    Ticket Sort(string customerText);
}
