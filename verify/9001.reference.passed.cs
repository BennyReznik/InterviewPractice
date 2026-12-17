public class ErrorReport
{
    private readonly ILogSource _source;

    public ErrorReport(ILogSource source)
    {
        _source = source;
    }

    /// <summary>The errors of each service, for the morning report.</summary>
    public List<ServiceErrors> ByService()
    {
        var byService = new Dictionary<string, (int Errors, LogEntry Last)>();
        foreach (var line in _source.ReadLines())
        {
            if (!LogParser.TryParse(line, out var entry)) continue;
            if (entry.Level is not (LogLevel.Error or LogLevel.Fatal)) continue;

            var service = entry.Service.ToLowerInvariant();
            var (errors, last) = byService.GetValueOrDefault(service);
            if (last is null || entry.Time >= last.Time) last = entry;
            byService[service] = (errors + 1, last);
        }
        return byService
            .Select(s => new ServiceErrors(s.Key, s.Value.Errors, s.Value.Last.Message))
            .OrderByDescending(s => s.Errors)
            .ThenBy(s => s.Service, StringComparer.Ordinal)
            .ToList();
    }
}
