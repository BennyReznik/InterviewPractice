public record ReadResult(Ticket Ticket, int Calls);

public static class TaskTests
{
    public static ReadResult Run(string customerText, string[] replies, ReaderOptions options)
    {
        var model = new ScriptedModel(customerText, replies, options.MaxAttempts);
        var ticket = new TicketReader(model, options).Read(customerText);
        return new(ticket, model.Calls);
    }

    class ScriptedModel(string customerText, string[] replies, int maxAttempts) : IChatModel
    {
        private List<Message> _last;
        public int Calls { get; private set; }

        public string Complete(List<Message> messages)
        {
            if (Calls == maxAttempts) throw new InvalidOperationException($"The model was called more than {maxAttempts} times (MaxAttempts).");
            if (Calls == replies.Length) throw new InvalidOperationException("The model was asked again after a valid reply, or the test has too few replies.");
            var expected = _last is null ? TicketPrompt.For(customerText) : [.. _last, new(Role.Assistant, replies[Calls - 1])];
            int extra = _last is null ? 0 : 1;
            if (messages.Count != expected.Count + extra || !messages.Take(expected.Count).SequenceEqual(expected))
                throw new InvalidOperationException(_last is null
                    ? "The first call should send exactly the messages of TicketPrompt.For."
                    : "A new attempt should send the messages of the last call, the model's reply unchanged, and one message about what is wrong.");
            if (extra == 1 && (messages[^1].Role != Role.User || string.IsNullOrWhiteSpace(messages[^1].Text)))
                throw new InvalidOperationException("The last message of a new attempt should be a user message that says what is wrong.");
            _last = messages.ToList();
            return replies[Calls++];
        }
    }
}
