public enum Role { System, User, Assistant, Tool }

/// <summary>Arguments: the JSON the model wrote for the tool. Id: the tool's result must say which call it answers.</summary>
public record ToolCall(string Id, string Name, string Arguments);

/// <summary>An Assistant message keeps the model's text and its tool calls. A Tool message has the id of the call it answers.</summary>
public record Message(Role Role, string Text, List<ToolCall> Calls = null, string ToolCallId = null);

/// <summary>What the model wants next: an answer (no calls), or tools to run, sometimes with some text too.</summary>
public record ModelTurn(string Text, List<ToolCall> Calls);

public interface IChatModel
{
    ModelTurn Complete(List<Message> messages);
}
