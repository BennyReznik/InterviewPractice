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
        throw new NotImplementedException();
    }
}
