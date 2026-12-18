public class ConversationTrimmer
{
    private readonly ITokenCounter _tokens;
    private readonly ModelLimits _limits;

    public ConversationTrimmer(ITokenCounter tokens, ModelLimits limits)
    {
        _tokens = tokens;
        _limits = limits;
    }

    /// <summary>The messages to send in the next call: the system message, then the newest part of the history that fits.</summary>
    public List<Message> Fit(Message system, List<Message> history)
    {
        throw new NotImplementedException();
    }
}
