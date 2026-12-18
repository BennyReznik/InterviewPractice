public class AgentRunner
{
    private readonly IChatModel _model;
    private readonly List<ITool> _tools;
    private readonly IApprover _approver;
    private readonly AgentOptions _options;

    public AgentRunner(IChatModel model, List<ITool> tools, IApprover approver, AgentOptions options)
    {
        _model = model;
        _tools = tools;
        _approver = approver;
        _options = options;
    }

    /// <summary>Lets the model use the tools until it answers the question.</summary>
    public AgentResult Run(string question)
    {
        var messages = AgentText.Start(question);
        for (int step = 1; step <= _options.MaxSteps; step++)
        {
            var turn = _model.Complete(messages);
            if (turn.Calls is not { Count: > 0 }) return new(AgentStatus.Answered, turn.Text);
            if (step == _options.MaxSteps) break;

            messages.Add(new(Role.Assistant, turn.Text, turn.Calls));
            foreach (var call in turn.Calls)
                messages.Add(new(Role.Tool, ResultOf(call), ToolCallId: call.Id));
        }
        return new(AgentStatus.StoppedAtLimit, null);
    }

    private string ResultOf(ToolCall call)
    {
        var tool = _tools.FirstOrDefault(t => t.Name == call.Name);
        if (tool is null) return AgentText.UnknownTool(call.Name);
        if (tool.NeedsApproval && !_approver.Approve(call)) return AgentText.Denied;
        try
        {
            return tool.Run(call.Arguments);
        }
        catch (ArgumentException e)
        {
            return AgentText.Failed(e.Message);
        }
    }
}
