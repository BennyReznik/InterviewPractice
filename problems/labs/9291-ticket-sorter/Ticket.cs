public enum Category { Billing, Delivery, Account, Other }

/// <summary>Where a customer's message goes, and whether someone must read it today.</summary>
public record Ticket(Category Category, bool Urgent);
