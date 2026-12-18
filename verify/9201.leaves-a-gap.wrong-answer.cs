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
        int left = _limits.ContextWindow - _limits.MaxOutputTokens - _tokens.Count(system);
        var chosen = new List<Message>();
        foreach (var turn in Enumerable.Reverse(Turns(history)))
        {
            int cost = turn.Sum(_tokens.Count);
            if (cost > left)
            {
                if (chosen.Count == 0) throw new ConversationTooLongException();
                continue;
            }
            left -= cost;
            chosen.InsertRange(0, turn);
        }
        return [system, .. chosen];
    }

    private static List<List<Message>> Turns(List<Message> history)
    {
        var turns = new List<List<Message>>();
        foreach (var message in history)
        {
            if (message.Role == Role.User) turns.Add([]);
            turns[^1].Add(message);
        }
        return turns;
    }
}
