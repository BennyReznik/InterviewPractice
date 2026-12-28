public static class TaskTests
{
    // Set by the app: sends the messages (as JSON) to the model and returns its reply.
    public static Func<string, string> Ask;

    public static Ticket Run(string customerText) => new TicketSorter(new RealModel()).Sort(customerText);

    class RealModel : IChatModel
    {
        public string Complete(List<Message> messages) =>
            Ask(System.Text.Json.JsonSerializer.Serialize(messages.Select(m => new { role = m.Role.ToString(), text = m.Text })));
    }
}
