/// <summary>Kind: ok, busy, rate (wait Seconds) or bad. Cost: what an ok reply costs.</summary>
public record Outcome(string Kind, int Seconds, decimal Cost);
public record ModelScript(string Name, List<Outcome> Outcomes);
public record Report(List<string> Log, List<string> Results);

public static class TaskTests
{
    public static Report Run(List<ModelScript> models, ClientRules rules, int requests)
    {
        var log = new List<string>();
        var client = new ReliableClient(models.Select(m => (IModel)new ScriptedModel(m, log)).ToList(), new LogClock(log), rules);
        var results = new List<string>();
        for (int i = 1; i <= requests; i++)
        {
            try
            {
                var a = client.Send($"question {i}");
                results.Add($"{a.Text} from {a.Model} ({a.Attempts} attempt{(a.Attempts == 1 ? "" : "s")})");
            }
            catch (BudgetExceededException) { results.Add("refused: budget used up"); }
            catch (BadRequestException) { results.Add("refused: bad request"); }
            catch (AllModelsFailedException) { results.Add("failed: every model failed"); }
        }
        return new(log, results);
    }

    private class LogClock(List<string> log) : IClock
    {
        public void Wait(TimeSpan time) => log.Add($"wait {time.TotalSeconds}s");
    }

    private class ScriptedModel(ModelScript script, List<string> log) : IModel
    {
        private int _calls;
        public string Name => script.Name;

        public ModelReply Send(string prompt)
        {
            if (_calls == script.Outcomes.Count) throw new InvalidOperationException($"{Name} was called more often than this test expects.");
            var o = script.Outcomes[_calls++];
            switch (o.Kind)
            {
                case "ok": log.Add($"{Name}: ok"); return new($"Answer to {prompt}", o.Cost);
                case "busy": log.Add($"{Name}: busy"); throw new ModelBusyException(Name);
                case "rate": log.Add($"{Name}: rate limited for {o.Seconds}s"); throw new RateLimitedException(Name, TimeSpan.FromSeconds(o.Seconds));
                default: log.Add($"{Name}: bad request"); throw new BadRequestException(Name);
            }
        }
    }
}
