public class ReliableClient
{
    private readonly List<IModel> _models;
    private readonly IClock _clock;
    private readonly ClientRules _rules;

    /// <summary>models: the main model first, then the fallbacks in order.</summary>
    public ReliableClient(List<IModel> models, IClock clock, ClientRules rules)
    {
        _models = models;
        _clock = clock;
        _rules = rules;
    }

    public Answer Send(string prompt)
    {
        throw new NotImplementedException();
    }
}
