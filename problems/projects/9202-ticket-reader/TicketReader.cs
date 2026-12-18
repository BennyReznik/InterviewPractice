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
        throw new NotImplementedException();
    }
}
