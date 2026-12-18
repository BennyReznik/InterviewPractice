public enum Category { Billing, Delivery, Account, Other }

/// <summary>A customer's message, ready for the right team. Priority: from 1 (can wait) to 4 (urgent).</summary>
public record Ticket(Category Category, int Priority, string Summary);

/// <summary>MaxAttempts: how often the model may be called for one message.</summary>
public record ReaderOptions(int MaxAttempts);
