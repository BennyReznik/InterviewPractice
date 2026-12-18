using System.Text.Json;

public class TicketReader
{
    private readonly IChatModel _model;
    private readonly ReaderOptions _options;

    public TicketReader(IChatModel model, ReaderOptions options)
    {
        _model = model;
        _options = options;
    }

    /// <summary>The customer's message as a ticket, or null when the model gave no valid answer, so a person reads it.</summary>
    public Ticket Read(string customerText)
    {
        var messages = TicketPrompt.For(customerText);
        for (int attempt = 1; attempt <= _options.MaxAttempts; attempt++)
        {
            var reply = _model.Complete(messages);
            var ticket = Parse(reply, out var error);
            if (ticket is not null) return ticket;
            messages.Add(new(Role.Assistant, reply));
            messages.Add(new(Role.User, $"That isn't valid: {error} Answer with only the corrected JSON object."));
        }
        return null;
    }

    private record Fields(string Category, int Priority, string Summary);

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private static Ticket Parse(string reply, out string error)
    {
        int start = reply.IndexOf('{'), end = reply.LastIndexOf('}');
        error = "there is no complete JSON object.";
        if (start < 0 || end < start) return null;

        Fields fields;
        try
        {
            fields = JsonSerializer.Deserialize<Fields>(reply[start..(end + 1)], Json);
        }
        catch (FormatException e)
        {
            error = e.Message;
            return null;
        }

        var category = Enum.GetNames<Category>().FirstOrDefault(n => n.Equals(fields.Category, StringComparison.OrdinalIgnoreCase));
        error = category is null ? "category must be Billing, Delivery, Account or Other."
            : fields.Priority is < 1 or > 4 ? "priority must be a whole number from 1 to 4."
            : string.IsNullOrWhiteSpace(fields.Summary) ? "summary is missing." : null;
        return error is null ? new(Enum.Parse<Category>(category), fields.Priority, fields.Summary) : null;
    }
}
