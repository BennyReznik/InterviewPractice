public static class TicketPrompt
{
    private const string Instructions = """
        You sort messages from customers. Answer with one JSON object and nothing else:
        {"category": "Billing", "priority": 2, "summary": "Charged twice for one order"}
        category: Billing, Delivery, Account or Other. priority: a whole number from 1 (can wait) to 4 (urgent).
        summary: one short sentence.
        """;

    /// <summary>The messages of the first call.</summary>
    public static List<Message> For(string customerText) => [new(Role.System, Instructions), new(Role.User, customerText)];
}
