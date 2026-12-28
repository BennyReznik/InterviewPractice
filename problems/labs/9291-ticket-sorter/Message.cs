public enum Role { System, User, Assistant }

public record Message(Role Role, string Text);

/// <summary>A real model: Claude Code on this computer answers.</summary>
public interface IChatModel
{
    /// <summary>The model's reply to the conversation. It remembers nothing, so send all the messages each time.
    /// The System messages are your instructions; the last message is from the User.</summary>
    string Complete(List<Message> messages);
}
