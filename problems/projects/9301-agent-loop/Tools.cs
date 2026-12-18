public interface ITool
{
    string Name { get; }

    /// <summary>True for tools that change something, such as a refund: a person approves each call first.</summary>
    bool NeedsApproval { get; }

    /// <summary>The result, as text for the model. Can throw.</summary>
    string Run(string arguments);
}

public interface IApprover
{
    /// <summary>Asks the user, and returns true when they say yes.</summary>
    bool Approve(ToolCall call);
}
