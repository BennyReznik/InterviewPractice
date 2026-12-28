using System.Text.Json;

public class TicketSorter
{
    // Your prompt. The model knows nothing about this shop: it only sees what you write here, and the message.
    private const string Instructions = """
        What is this customer's message about?
        """;

    private readonly IChatModel _model;

    public TicketSorter(IChatModel model)
    {
        _model = model;
    }

    /// <summary>The customer's message as a ticket.</summary>
    public Ticket Sort(string customerText)
    {
        var reply = _model.Complete([new(Role.System, Instructions), new(Role.User, customerText)]);

        // Turn the reply into a ticket. Decide in the prompt what the reply should look like.
        return new Ticket(Enum.Parse<Category>(reply), Urgent: false);
    }
}
