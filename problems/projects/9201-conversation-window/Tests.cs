public record Sent(List<Message> Messages, bool TooLong);

public static class TaskTests
{
    public static Sent Run(Message system, List<Message> history, ModelLimits limits)
    {
        var before = history.ToList();
        try
        {
            var messages = new ConversationTrimmer(new WordCounter(), limits).Fit(system, history);
            if (!history.SequenceEqual(before)) throw new InvalidOperationException("The history was changed. The app still needs all of it.");
            return new(messages, false);
        }
        catch (ConversationTooLongException)
        {
            return new(null, true);
        }
    }
}
