public enum Role { System, User, Assistant }

public record Message(Role Role, string Text);

public interface IChatModel
{
    /// <summary>The model's reply to the conversation. It remembers nothing, so send all the messages each time.
    /// A real client is async; this one isn't, to keep the task small.</summary>
    string Complete(List<Message> messages);
}
