public class ReliableClient
{
    private readonly List<IModel> _models;
    private readonly IClock _clock;
    private readonly ClientRules _rules;
    private decimal _spent;

    /// <summary>models: the main model first, then the fallbacks in order.</summary>
    public ReliableClient(List<IModel> models, IClock clock, ClientRules rules)
    {
        _models = models;
        _clock = clock;
        _rules = rules;
    }

    public Answer Send(string prompt)
    {
        if (_spent >= _rules.DailyBudget) throw new BudgetExceededException(_spent);
        int attempts = 0;
        foreach (var model in _models)
        {
            int wait = _rules.FirstDelaySeconds;
            for (int i = 1; i <= _rules.MaxAttempts; i++)
            {
                attempts++;
                bool last = i == _rules.MaxAttempts;
                try
                {
                    var reply = model.Send(prompt);
                    _spent += reply.Cost;
                    return new(reply.Text, model.Name, attempts);
                }
                catch (RateLimitedException e)
                {
                    if (e.RetryAfter.TotalSeconds > _rules.MaxDelaySeconds) break;
                    if (!last) _clock.Wait(e.RetryAfter);
                }
                catch (ModelBusyException)
                {
                    if (!last) _clock.Wait(TimeSpan.FromSeconds(wait));
                    wait = Math.Min(wait * 2, _rules.MaxDelaySeconds);
                }
            }
        }
        throw new AllModelsFailedException();
    }
}
