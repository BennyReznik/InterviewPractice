public enum AgentStatus { Answered, StoppedAtLimit }

/// <summary>Answer: the model's final text, or null when the agent stopped at the limit.</summary>
public record AgentResult(AgentStatus Status, string Answer);

/// <summary>MaxSteps: how often the model may be called for one question.</summary>
public record AgentOptions(int MaxSteps);

public static class AgentText
{
    public static List<Message> Start(string question) =>
        [new(Role.System, "You help customers of an online shop. Use the tools to look things up."), new(Role.User, question)];

    public static string UnknownTool(string name) => $"Error: there is no tool named {name}.";
    public static string Failed(string error) => $"Error: {error}";
    public const string Denied = "The user said no. Don't try this again.";
}
