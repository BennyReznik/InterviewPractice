using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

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
            var ticket = Parse(reply, out string error);
            if (ticket is not null) return ticket;
            messages.Add(new(Role.Assistant, reply));
            messages.Add(new(Role.User, $"That isn't valid: {error} Answer with only the corrected JSON object."));
        }
        return null;
    }

    private static Ticket Parse(string reply, out string error)
    {
        error = null;
        try
        {
            var node = JsonNode.Parse(Regex.Match(reply, @"\{.*\}", RegexOptions.Singleline).Value);
            var name = (string)node["category"];
            int priority = (int)node["priority"];
            var summary = (string)node["summary"];
            foreach (var category in Enum.GetValues<Category>())
                if (string.Equals(category.ToString(), name, StringComparison.OrdinalIgnoreCase) && priority is >= 1 and <= 4 && summary?.Trim().Length > 0)
                    return new(category, priority, summary);
            error = "a field is missing or has a wrong value.";
        }
        catch (Exception e)
        {
            error = e.Message;
        }
        return null;
    }
}
